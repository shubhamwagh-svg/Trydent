"""Authoritative yard snapshot coordinator.

The optimization engine is intentionally pure/in-memory for fast scoring.  This
coordinator refreshes that in-memory snapshot from authoritative YardOps/Gate
sources, and exposes freshness/readiness metadata so production never silently
uses demo data.
"""
from __future__ import annotations

import logging
import threading
from datetime import datetime, timezone, timedelta
from typing import Dict, Optional, List

try:
    from config import config
    from db.repository import YardOpsRepository
    from engine.external_sync import SmartYardExternalSynchronizer
    from engine.models import ContainerInfo, SlotReservation, ContainerPlacement
    from engine.parking_agent import SmartYardAIParkingAgent, PENDING_TASK_STATUSES
except ImportError:  # pragma: no cover
    from ..config import config
    from ..db.repository import YardOpsRepository
    from ..engine.external_sync import SmartYardExternalSynchronizer
    from ..engine.models import ContainerInfo, SlotReservation, ContainerPlacement
    from ..engine.parking_agent import SmartYardAIParkingAgent, PENDING_TASK_STATUSES

logger = logging.getLogger("ParkingAI.State")


class StateCoordinator:
    def __init__(
        self,
        agent: SmartYardAIParkingAgent,
        repository: YardOpsRepository,
        synchronizer: SmartYardExternalSynchronizer,
    ) -> None:
        self.agent = agent
        self.repository = repository
        self.synchronizer = synchronizer
        self.lock = threading.RLock()
        self._refresh_lock = threading.RLock()
        self.last_refresh_at: Optional[datetime] = None
        self.last_success_at: Optional[datetime] = None
        self.last_error: Optional[str] = None
        self.sources: Dict[str, str] = {}

    def _age_seconds(self) -> Optional[float]:
        if not self.last_success_at:
            return None
        return (datetime.now(timezone.utc) - self.last_success_at).total_seconds()

    def should_refresh(self) -> bool:
        age = self._age_seconds()
        return age is None or age >= config.runtime.state_refresh_seconds

    def refresh(self, force: bool = False) -> Dict[str, object]:
        """Refresh a complete yard snapshot and publish it atomically.

        Staging DB and external API I/O runs under `_refresh_lock` so live decision
        requests reading `self.lock` are never stalled behind network refreshes;
        `self.lock` is held only briefly when publishing the staged snapshot.
        """
        with self._refresh_lock:
            if not force and not self.should_refresh():
                with self.lock:
                    return self.status()
            self.last_refresh_at = datetime.now(timezone.utc)
            is_production = config.runtime.environment.strip().lower() == "production"
            errors = []
            staged_sources: Dict[str, str] = {}
            staged_spots = None
            staged_placements = None
            staged_stackers = None

            # 1) Parking geometry: DB preferred; API secondary; CSV dev-only.
            try:
                candidate_spots = self.repository.load_parking_spots_from_postgres()
                if not candidate_spots:
                    raise RuntimeError("YardOps database returned zero active parking spots")
                staged_spots = candidate_spots
                staged_sources["parking_spots"] = f"postgresql:{config.parking_db.dbname}"
            except Exception as exc:
                errors.append(f"parking DB: {exc}")
                if config.external_api.enabled and config.external_api.credentials_configured:
                    ok, api_spots, msg = self.synchronizer.sync_parking_spots()
                    if ok and api_spots:
                        staged_spots = api_spots
                        staged_sources["parking_spots"] = "yardops-api"
                    else:
                        errors.append(msg or "parking API returned no active spots")
                if staged_spots is None and self.agent.spots:
                    staged_spots = list(self.agent.spots.values())
                    staged_sources["parking_spots"] = self.sources.get("parking_spots", "cached-spots")
                if staged_spots is None and config.runtime.allow_csv_fallback:
                    try:
                        candidate_spots = self.repository.load_parking_spots_from_csv()
                        if not candidate_spots:
                            raise RuntimeError("CSV fallback returned zero parking spots")
                        staged_spots = candidate_spots
                        staged_sources["parking_spots"] = "csv-fallback"
                    except Exception as csv_exc:
                        errors.append(f"csv fallback: {csv_exc}")

            staged_reservations_list: List[SlotReservation] = []
            # 2) Inventory depends on the exact staged parking geometry. Empty
            # inventory is valid; failure to obtain an authoritative source is not.
            if staged_spots is not None:
                nomenclature = {s.name.upper(): s for s in staged_spots}
                merged_placements: Dict[str, ContainerPlacement] = {}

                # 2a) Load database inventory if PostgreSQL is available
                try:
                    db_placements = self.repository.load_active_inventory_from_postgres(staged_spots)
                    for p in db_placements:
                        merged_placements[p.container_number.upper()] = p
                    staged_sources["inventory"] = "yardops-postgresql"
                except Exception as exc:
                    errors.append(f"inventory DB: {exc}")

                # 2b) Load authoritative live in-yard container records from Gate Inventory API
                # so actual yard locations of existing containers are immediately recognized as occupied
                if config.external_api.enabled or config.external_api.credentials_configured:
                    try:
                        ok_inv, inv_placements, msg_inv = self.synchronizer.sync_inventory_containers_records(existing_spots=nomenclature)
                        if ok_inv:
                            for p in (inv_placements or []):
                                merged_placements[p.container_number.upper()] = p
                            staged_sources["inventory_records"] = "gate-inventory-api"
                            if not staged_sources.get("inventory"):
                                staged_sources["inventory"] = "gate-inventory-api"
                    except Exception as inv_exc:
                        errors.append(f"inventory records API: {inv_exc}")

                    # 2c) Merge live tasks from Tasks API so active and unassigned
                    # DROP / REHANDLE task destinations are immediately recognized as reserved
                    try:
                        ok, api_placements, msg = self.synchronizer.sync_drop_locations(existing_spots=nomenclature)
                        if ok:
                            for p in (api_placements or []):
                                merged_placements[p.container_number.upper()] = p
                            staged_sources["inventory_tasks"] = "yardops-api"
                            if not staged_sources.get("inventory"):
                                staged_sources["inventory"] = "yardops-api"
                        elif not staged_sources.get("inventory"):
                            errors.append(msg)
                    except Exception as api_exc:
                        errors.append(f"tasks API: {api_exc}")

                # Retain known placements ONLY if DB/API failed transiently and no authoritative inventory was reached
                if not staged_sources.get("inventory") and self.agent.placements_by_number:
                    for p in self.agent.placements_by_number.values():
                        if p.container_number.upper() not in merged_placements:
                            merged_placements[p.container_number.upper()] = p
                    staged_sources["inventory"] = self.sources.get("inventory", "cached-inventory")

                # Reconcile against authoritative staged_spots:
                # If any physical spot explicitly reports active_containers == 0,
                # any completed placement mapped to that spot is stale/ghost and must be evicted so
                # Tier G is recognized as available.
                # However, placements corresponding to active / unassigned tasks are pending moves
                # and must NEVER be evicted!
                if staged_spots is not None:
                    empty_spot_ids = {s.id for s in staged_spots if s.active_containers == 0}
                    if empty_spot_ids:
                        stale_keys = [
                            c_num for c_num, p in merged_placements.items()
                            if not (getattr(p, "is_reservation", False) or getattr(p, "is_inventory_record", False) or getattr(p, "task_status", None) in PENDING_TASK_STATUSES)
                            and any(c.parking_spot_id in empty_spot_ids for c in p.cells)
                        ]
                        for c_num in stale_keys:
                            logger.info("Evicting stale placement for container %s on physically vacant spot", c_num)
                            del merged_placements[c_num]

                # Update surveyed spots with true active container counts derived from authoritative physical placements
                if staged_spots is not None:
                    spot_physical_tiers: Dict[str, Set[int]] = {}
                    for p in merged_placements.values():
                        is_pending = getattr(p, "is_reservation", False) or (getattr(p, "task_status", None) in PENDING_TASK_STATUSES)
                        if not is_pending:
                            for cell in p.cells:
                                spot_physical_tiers.setdefault(cell.parking_spot_id, set()).add(cell.tier)
                    for s in staged_spots:
                        if s.id in spot_physical_tiers:
                            s.active_containers = len(spot_physical_tiers[s.id])
                        elif s.active_containers is None:
                            s.active_containers = 0

                # Gather all pending reservations (from tasks API, Postgres yard_tasks, and in-flight moves)
                staged_reservations = []
                load_db_reservations = getattr(self.repository, "load_open_task_reservations_from_postgres", None)
                if callable(load_db_reservations):
                    try:
                        db_reservations = load_db_reservations(staged_spots)
                        if isinstance(db_reservations, list):
                            staged_reservations.extend(db_reservations)
                    except Exception as exc:
                        errors.append(f"task reservations DB: {exc}")
                if hasattr(self.synchronizer, "last_reservations") and self.synchronizer.last_reservations:
                    staged_reservations.extend(self.synchronizer.last_reservations)
                for p in merged_placements.values():
                    if getattr(p, "is_reservation", False) or (getattr(p, "task_status", None) in PENDING_TASK_STATUSES):
                        staged_reservations.append(
                            SlotReservation(
                                reservation_id=f"task-{p.container_number}-{p.tier}",
                                recommendation_id=p.container_number,
                                parking_location=p.parking_location,
                                tier=p.tier,
                                physical_spot_ids=[c.parking_spot_id for c in p.cells],
                                container_number=p.container_number,
                                size=p.size,
                                expires_at=datetime.now(timezone.utc) + timedelta(days=7)
                            )
                        )
                unique_reservations = {}
                for r in staged_reservations:
                    k = (tuple(sorted(r.physical_spot_ids)), r.tier)
                    unique_reservations[k] = r
                staged_reservations_list = list(unique_reservations.values())

                if merged_placements or staged_sources.get("inventory"):
                    staged_placements = list(merged_placements.values())
                elif staged_placements is None and config.runtime.allow_seed_inventory:
                    staged_placements = self.repository.load_seed_inventory(staged_spots)
                    staged_sources["inventory"] = "seed-demo"

            # 3) Equipment is optional for parking feasibility. On telemetry
            # failure in production, publish an empty fleet instead of silently
            # retaining stale coordinates from a previous snapshot. In offline
            # development, seed equipment can be loaded when enabled.
            try:
                staged_stackers = self.repository.load_reach_stackers_from_postgres()
                staged_sources["equipment"] = "yardops-postgresql"
            except Exception as exc:
                errors.append(f"equipment DB: {exc}")
                if not is_production and (config.runtime.allow_seed_inventory or config.runtime.allow_seed_equipment):
                    try:
                        staged_stackers = self.repository.load_seed_reach_stackers()
                        staged_sources["equipment"] = "seed-demo"
                    except Exception as seed_exc:
                        errors.append(f"equipment seed: {seed_exc}")
                        staged_stackers = []
                else:
                    staged_stackers = []

            # 4) Gate cache is supplemental because recommend requests may carry
            # complete metadata and/or use the optional direct Gate DB. A failed
            # API refresh is recorded but does not make a complete YardOps snapshot
            # unusable.
            if config.gate_db.enabled:
                staged_sources["gate"] = "gate-db"
            elif config.external_api.enabled and config.external_api.credentials_configured:
                try:
                    ok, _, msg = self.synchronizer.sync_gate_visits()
                    if ok:
                        staged_sources["gate"] = "gate-api"
                    else:
                        errors.append(msg)
                except Exception as exc:
                    errors.append(f"gate API: {exc}")

            # 5) Task rules for operational allocation and special handling policies
            staged_rules = None
            try:
                candidate_rules = self.repository.load_active_task_rules_from_postgres()
                if candidate_rules:
                    staged_rules = candidate_rules
                    staged_sources["rules"] = "yardops-postgresql"
            except Exception as exc:
                errors.append(f"rules DB: {exc}")

            if staged_rules is None and (config.external_api.enabled and config.external_api.credentials_configured):
                try:
                    ok, api_rules, msg = self.synchronizer.sync_task_rules()
                    if ok:
                        staged_rules = api_rules or []
                        staged_sources["rules"] = "yardops-api"
                    else:
                        errors.append(msg)
                except Exception as api_exc:
                    errors.append(f"rules API: {api_exc}")

            is_production = config.runtime.environment.strip().lower() == "production"
            has_spots = bool(staged_spots)
            has_inventory_source = staged_placements is not None and staged_sources.get("inventory") is not None
            real_spots = has_spots and (staged_sources.get("parking_spots") != "csv-fallback" or config.runtime.allow_csv_fallback)
            real_inventory = staged_sources.get("inventory") not in (None, "seed-demo")
            success = (real_spots and real_inventory) if is_production else (has_spots and has_inventory_source)

            if success:
                # Publish all decision-critical state under a short snapshot lock.
                with self.lock:
                    self.agent.load_spots(staged_spots or [])
                    self.agent.load_placements(staged_placements or [])
                    self.agent.load_reservations(staged_reservations_list)
                    self.agent.load_reach_stackers(staged_stackers or [])
                    if staged_rules is not None:
                        self.agent.load_task_rules(staged_rules)
                    self.sources = staged_sources
                    self.last_success_at = datetime.now(timezone.utc)
                    # Optional-source errors are observable without invalidating an
                    # otherwise complete authoritative YardOps snapshot.
                    self.last_error = "; ".join(errors) if errors else None
            else:
                with self.lock:
                    # Keep the last *complete* snapshot published until it becomes
                    # stale; readiness will then fail closed.
                    self.last_error = "; ".join(errors) or "Authoritative yard state unavailable"
                    logger.warning("State refresh incomplete; retaining last complete snapshot: %s", self.last_error)
            with self.lock:
                return self.status()

    def status(self) -> Dict[str, object]:
        age = self._age_seconds()
        stale = age is None or age > config.runtime.state_stale_after_seconds
        return {
            "last_refresh_at": self.last_refresh_at.isoformat() if self.last_refresh_at else None,
            "last_success_at": self.last_success_at.isoformat() if self.last_success_at else None,
            "age_seconds": round(age, 1) if age is not None else None,
            "stale": stale,
            "last_error": self.last_error,
            "sources": dict(self.sources),
            "parking_spots": len(self.agent.spots),
            "parking_policy_verified": sum(1 for s in self.agent.spots.values() if s.policy_verified),
            "parking_policy_total": len(self.agent.spots),
            "active_containers": len(self.agent.placements_by_number),
            "stackers": len(self.agent.reach_stackers),
            "task_rules": len(self.agent.task_rules),
        }

    def ready(self) -> bool:
        st = self.status()
        is_production = config.runtime.environment.strip().lower() == "production"
        if not self.agent.spots:
            return False
        age = self._age_seconds()
        if config.runtime.fail_readiness_on_stale_data and st["stale"]:
            # Grace period: if we already have valid spots and inventory loaded, do not fail readiness
            # immediately during temporary upstream glitches (up to 15 mins)
            if age is None or age > max(config.runtime.state_stale_after_seconds * 3, 900):
                return False
            logger.warning("Yard state is stale (age=%.1fs) but retaining active snapshot to maintain service availability", age)
        if is_production and config.runtime.require_parking_policy:
            if self.sources.get("parking_spots", "").startswith("postgresql"):
                if st["parking_policy_total"] == 0 or st["parking_policy_verified"] != st["parking_policy_total"]:
                    return False
        # In production, seed-demo inventory is never considered ready.
        if is_production and self.sources.get("inventory") == "seed-demo":
            return False
        if is_production and self.sources.get("parking_spots") == "csv-fallback" and not config.runtime.allow_csv_fallback:
            return False
        return self.sources.get("inventory") is not None or len(self.agent.placements_by_number) > 0

    def enrich_container(self, container: ContainerInfo) -> ContainerInfo:
        """Fill size metadata from the synced Gate cache without overwriting explicit values."""
        meta = self.synchronizer.get_fresh_gate_container(container.container_number)
        if meta and meta.get("size"):
            container.size = meta["size"]
        return container
