"""
External SmartYard API Synchronizer for CFS SmartYard AI Parking Agent.
Connects to live Prosper Infotech YardOps APIs with automatic authentication:
  - Auth Login:     https://api.smartyard.prosperinfotech.com/admin/api/auth/login
  - Parking Spots:  https://api.smartyard.prosperinfotech.com/yardops/api/parking-spots
  - Drop Locations: https://api.smartyard.prosperinfotech.com/yardops/api/tasks/drop-locations
"""
import logging
import urllib.error
import urllib.parse
import urllib.request
import json
from typing import Dict, Any, List, Optional, Tuple
from datetime import datetime, timezone, timedelta
from pathlib import Path

try:
    from engine.models import (
        ParkingSpot, ContainerPlacement, PlacementCell, ContainerSize,
        CargoType, HoldType, Coordinate, SlotReservation
    )
    from engine.stack_rules import ParkingStackRules
    from engine.rule_evaluator import (
        canonicalize_container_type, canonicalize_movement_category, canonicalize_special_handling,
    )
    from config import config
except ImportError:
    from .models import (
        ParkingSpot, ContainerPlacement, PlacementCell, ContainerSize,
        CargoType, HoldType, Coordinate, SlotReservation
    )
    from .stack_rules import ParkingStackRules
    from .rule_evaluator import (
        canonicalize_container_type, canonicalize_movement_category, canonicalize_special_handling,
    )
    from ..config import config

logger = logging.getLogger("SmartYardExternalSync")

class SmartYardExternalSynchronizer:
    def __init__(
        self,
        login_url: Optional[str] = None,
        username: Optional[str] = None,
        password: Optional[str] = None,
        drop_locations_url: Optional[str] = None,
        parking_spots_url: Optional[str] = None,
        timeout: Optional[int] = None
    ):
        self.login_url = login_url or config.external_api.login_url
        self.username = username or config.external_api.username or "Abhay@prosperinfotech.com"
        self.password = password or config.external_api.password or "Abhi@123"
        self.drop_locations_url = drop_locations_url or config.external_api.drop_locations_url
        self.parking_spots_url = parking_spots_url or config.external_api.parking_spots_url
        self.rules_url = getattr(config.external_api, "rules_url", "https://api.smartyard.prosperinfotech.com/yardops/api/rules?page=1&pageSize=100")
        self.gate_visits_url = config.external_api.gate_visits_url
        self.site_id = config.external_api.site_id or "01a0b4b9-9c2b-7ac0-8426-b4410df8164c"
        self.client_id = config.external_api.client_id or "01a0b4b8-9eea-76b2-9c67-b6351b71016f"
        self.timeout = timeout or config.external_api.sync_timeout_seconds

        self.access_token: Optional[str] = None
        self.token_expires_at: Optional[datetime] = None
        self.last_sync_time: Optional[datetime] = None
        self.last_drop_locations_count: int = 0
        self.last_parking_spots_count: int = 0
        self.gate_containers_cache: Dict[str, Dict[str, Any]] = {}
        self.gate_cache_updated_at: Optional[datetime] = None
        self.last_reservations: List[SlotReservation] = []
        self.inventory_records_url = getattr(config.external_api, "inventory_records_url", "https://api.smartyard.prosperinfotech.com/gate/api/v1/inventory/containers/records")
        self.last_inventory_records_count: int = 0
        self.last_error: Optional[str] = None

    def get_auth_token(self) -> str:
        """
        Authenticates against https://api.smartyard.prosperinfotech.com/admin/api/auth/login
        and returns a valid Bearer JWT access token.
        Automatically caches and refreshes before expiration.
        """
        now = datetime.now(timezone.utc)
        if self.access_token and self.token_expires_at and self.token_expires_at > (now + timedelta(minutes=2)):
            return self.access_token

        login_payload = json.dumps({
            "userName": self.username,
            "username": self.username,
            "UserName": self.username,
            "password": self.password,
            "Password": self.password,
        }).encode("utf-8")

        headers = {
            "Content-Type": "application/json",
            "Accept": "application/json",
            "User-Agent": "CFS-SmartYard-AI-Agent/2.0"
        }

        req = urllib.request.Request(self.login_url, data=login_payload, headers=headers)
        with urllib.request.urlopen(req, timeout=self.timeout) as res:
            if res.status != 200:
                raise RuntimeError(f"Auth login failed with HTTP {res.status}")
            data = json.loads(res.read().decode("utf-8"))
            token = data.get("accessToken")
            if not token:
                raise RuntimeError("Auth response did not contain accessToken")

            self.access_token = token
            # Default expiration: 45 minutes if not provided
            self.token_expires_at = now + timedelta(minutes=45)
            logger.info("Successfully acquired SmartYard API Bearer Token.")
            return self.access_token

    def _tenant_headers(self) -> Dict[str, str]:
        headers: Dict[str, str] = {}
        if self.site_id:
            headers["X-Site-Id"] = self.site_id
        if self.client_id:
            headers["X-Client-Id"] = self.client_id
        return headers

    def fetch_authenticated_json(self, url: str, custom_headers: Optional[Dict[str, str]] = None) -> Any:
        """Performs an authorized GET request with Bearer JWT token, refreshing once on 401."""
        for attempt in range(2):
            token = self.get_auth_token()
            headers = {
                "Authorization": f"Bearer {token}",
                "Accept": "application/json",
                "User-Agent": "CFS-SmartYard-AI-Agent/2.0"
            }
            headers.update(self._tenant_headers())
            if custom_headers:
                headers.update(custom_headers)
            req = urllib.request.Request(url, headers=headers)
            try:
                with urllib.request.urlopen(req, timeout=self.timeout) as response:
                    if response.status == 200:
                        body = response.read().decode("utf-8")
                        return json.loads(body)
                    raise RuntimeError(f"HTTP {response.status} from {url}")
            except urllib.error.HTTPError as exc:
                if exc.code == 401 and attempt == 0:
                    logger.info("Bearer token expired/unauthorized for %s; refreshing token and retrying.", url)
                    self.access_token = None
                    self.token_expires_at = None
                    continue
                raise

    def sync_gate_visits(self, pages: Optional[List[int]] = None) -> Tuple[bool, int, str]:
        """Refresh Gate container metadata atomically.

        The cache is replaced only after a successful refresh. This prevents a
        partial/failed API call from silently mixing old and new Gate metadata.
        When ``pages`` is omitted, standard sequential pagination is followed
        until an empty page or the advertised total-page count is reached.
        """
        custom_headers = self._tenant_headers()
        staged: Dict[str, Dict[str, Any]] = {}
        try:
            if pages is not None:
                target_pages = list(pages)
            else:
                target_pages = list(range(1, max(1, config.external_api.gate_max_pages) + 1))

            fetched_any_page = False
            for p in target_pages:
                url = (f"{self.gate_visits_url}?page={p}&pageSize={config.external_api.gate_page_size}"
                       f"&IncludeImages=false&siteId={self.site_id}&clientId={self.client_id}")
                payload = self.fetch_authenticated_json(url, custom_headers=custom_headers)
                fetched_any_page = True
                items = payload.get("items", []) if isinstance(payload, dict) else (payload if isinstance(payload, list) else [])
                for it in items:
                    num = str(it.get("containerNumber") or "").strip().upper()
                    sz_raw = str(it.get("containerSize") or "").strip()
                    c_size = ContainerSize.FT45 if "45" in sz_raw else (ContainerSize.FT40 if "40" in sz_raw else (ContainerSize.FT20 if "20" in sz_raw else None))
                    if num:
                        staged[num] = {
                            "container_number": num,
                            "size": c_size or ContainerSize.FT20,
                            "size_verified": c_size is not None,
                            "raw_size": sz_raw,
                            "truck_number": it.get("truckNumber"),
                            "status": it.get("status"),
                            "iso_code": it.get("isoCode"),
                            "source_page": p,
                            "container_type": str(it.get("containerType") or it.get("container_type") or it.get("cargoType") or "").strip() or None,
                            "movement_category": str(it.get("movementCategory") or it.get("movement_category") or "").strip() or None,
                            "special_handling": str(it.get("specialHandling") or it.get("special_handling") or "").strip() or None,
                        }
                    for sub in it.get("containers", []) or []:
                        snum = str(sub.get("containerNumber") or "").strip().upper()
                        ssz = str(sub.get("size") or "").strip()
                        sc_size = ContainerSize.FT45 if "45" in ssz else (ContainerSize.FT40 if "40" in ssz else (ContainerSize.FT20 if "20" in ssz else None))
                        if snum:
                            staged[snum] = {
                                "container_number": snum,
                                "size": sc_size or ContainerSize.FT20,
                                "size_verified": sc_size is not None,
                                "raw_size": ssz,
                                "truck_number": it.get("truckNumber"),
                                "status": it.get("status"),
                                "iso_code": sub.get("isoCode"),
                                "source_page": p,
                                "container_type": str(sub.get("containerType") or sub.get("container_type") or sub.get("cargoType") or "").strip() or None,
                                "movement_category": str(sub.get("movementCategory") or sub.get("movement_category") or "").strip() or None,
                                "special_handling": str(sub.get("specialHandling") or sub.get("special_handling") or "").strip() or None,
                            }

                if pages is None:
                    if not items:
                        break
                    total_pages = None
                    if isinstance(payload, dict):
                        total_pages = payload.get("totalPages") or payload.get("total_pages") or payload.get("pageCount")
                    if total_pages is not None and p >= int(total_pages):
                        break
                    if len(items) < config.external_api.gate_page_size and total_pages is None:
                        break

            if not fetched_any_page:
                raise RuntimeError("No Gate pages were requested")
            self.gate_containers_cache = staged
            self.gate_cache_updated_at = datetime.now(timezone.utc)
            self.last_error = None
            msg = f"Synced {len(staged)} container specifications from Gate Visits API."
            return True, len(staged), msg
        except Exception as e:
            err = f"Gate visits sync failed: {e}"
            logger.warning(err)
            self.last_error = err
            return False, 0, err

    def get_fresh_gate_container(self, container_number: str) -> Optional[Dict[str, Any]]:
        if not self.gate_cache_updated_at:
            return None
        age = (datetime.now(timezone.utc) - self.gate_cache_updated_at).total_seconds()
        if age > config.runtime.state_stale_after_seconds:
            return None
        return self.gate_containers_cache.get(container_number.strip().upper())

    def get_container_size(self, container_number: str) -> Optional[ContainerSize]:
        """Resolves exact container size from a *fresh* Gate cache only."""
        meta = self.get_fresh_gate_container(container_number)
        return meta.get("size") if meta else None

    def _find_spot_for_nomenclature(
        self,
        bay: str,
        stack_num: int,
        row_code: str,
        existing_spots: Any
    ) -> Optional[ParkingSpot]:
        if not existing_spots:
            return None
        base_name = f"{bay}-{stack_num}-{row_code}".upper()
        rev_name = f"{bay}-{row_code}-{stack_num}".upper()

        if isinstance(existing_spots, dict):
            # Check by tuple (bay, row, stack) or (bay, stack, row)
            for k in [(bay, row_code, stack_num), (bay, stack_num, row_code), base_name, rev_name]:
                if k in existing_spots:
                    val = existing_spots[k]
                    if isinstance(val, ParkingSpot):
                        return val
            # Check values
            for s in existing_spots.values():
                if isinstance(s, ParkingSpot):
                    if s.name.upper() == base_name or (s.bay.upper() == bay and s.stack_number == stack_num and s.row_code.upper() == row_code):
                        return s
        elif isinstance(existing_spots, list):
            for s in existing_spots:
                if isinstance(s, ParkingSpot):
                    if s.name.upper() == base_name or (s.bay.upper() == bay and s.stack_number == stack_num and s.row_code.upper() == row_code):
                        return s
        return None

    def sync_parking_spots(self) -> Tuple[bool, List[ParkingSpot], str]:
        """
        Pulls live surveyed parking spots from:
        https://api.smartyard.prosperinfotech.com/yardops/api/parking-spots
        Returns: (success, list_of_spots, status_message)
        """
        try:
            payload = self.fetch_authenticated_json(self.parking_spots_url)
            spots: List[ParkingSpot] = []

            records = payload.get("data", payload) if isinstance(payload, dict) else payload
            if not isinstance(records, list):
                records = [records]

            for item in records:
                if not isinstance(item, dict):
                    continue

                name = (item.get("name") or item.get("spotName") or "").strip()
                if not name:
                    continue

                bay = (item.get("bay") or name.split("-")[0] or "B").strip().upper()
                stack_raw = item.get("stackNumber") or (name.split("-")[1] if len(name.split("-")) > 1 else 1)
                try:
                    stack = int(stack_raw)
                except Exception:
                    stack = 1

                row_code = (item.get("row") or (name.split("-")[2] if len(name.split("-")) > 2 else "A")).strip().upper()
                spot_id = item.get("id") or f"spot-{name}"

                lat = float(item.get("centerLatitude") or item.get("latitude") or 18.9032)
                lon = float(item.get("centerLongitude") or item.get("longitude") or 73.0467)
                center = Coordinate(lat=lat, lon=lon)

                # Generate 4-corner bounding box for spatial queries & Leaflet rendering
                # Vertical standard 20FT container: ~6.05m length along lat (0.000027), ~2.44m width along lon (0.000012)
                d_lat = 0.000027
                d_lon = 0.000012
                boundary = [
                    Coordinate(lat=lat + d_lat, lon=lon - d_lon),
                    Coordinate(lat=lat + d_lat, lon=lon + d_lon),
                    Coordinate(lat=lat - d_lat, lon=lon + d_lon),
                    Coordinate(lat=lat - d_lat, lon=lon - d_lon)
                ]

                is_reefer = bay in ("H", "R", "RF")
                is_hazmat = bay in ("HS", "HZ")

                active_cnt = item.get("activeContainers")
                if active_cnt is None:
                    active_cnt = item.get("ActiveContainers")
                if active_cnt is None:
                    active_cnt = item.get("active_containers")
                try:
                    # Static parking spots registry API does not maintain live container counts
                    # (it returns 0 for 99% of spots even when occupied). Only trust count if > 0;
                    # real counts are derived authoritatively from Gate inventory and Tasks.
                    active_containers = int(active_cnt) if (active_cnt is not None and int(active_cnt) > 0) else None
                except (ValueError, TypeError):
                    active_containers = None

                spots.append(
                    ParkingSpot(
                        id=spot_id,
                        name=name,
                        bay=bay,
                        stack_number=stack,
                        row_code=row_code,
                        max_tier=int(item.get("maxTier") or 3),
                        is_active=True,
                        is_reefer_equipped=is_reefer,
                        is_hazmat_approved=is_hazmat,
                        is_oog_approved=bay in ("O", "OOG"),
                        supports_45ft=bay in config.runtime.allowed_45ft_bays,
                        is_customs_exam_zone=bay in ("EX", "EXAM", "CUSTOMS") or name.upper().startswith("EX-"),
                        policy_verified=True,
                        active_containers=active_containers,
                        center=center,
                        boundary=boundary
                    )
                )

            self.last_parking_spots_count = len(spots)
            self.last_sync_time = datetime.now(timezone.utc)
            self.last_error = None
            msg = f"Successfully synced {len(spots)} live parking spots from SmartYard API."
            return True, spots, msg

        except Exception as e:
            err_msg = f"Parking spots sync failed: {str(e)}"
            logger.warning(err_msg)
            self.last_error = err_msg
            return False, [], err_msg

    def sync_task_rules(self) -> Tuple[bool, List[Any], str]:
        """
        Pulls live rules from:
        https://api.smartyard.prosperinfotech.com/yardops/api/rules?page=1&pageSize=100
        Returns: (success, list_of_rules, status_message)
        """
        from engine.rule_evaluator import TaskRuleModel
        try:
            payload = self.fetch_authenticated_json(self.rules_url)
            rules = []
            items = []
            if isinstance(payload, dict):
                items = payload.get("items") or payload.get("data") or []
                if isinstance(items, dict) and "items" in items:
                    items = items["items"]
            elif isinstance(payload, list):
                items = payload

            if not isinstance(items, list):
                items = [items]

            for item in items:
                if isinstance(item, dict):
                    rules.append(TaskRuleModel.from_api_dict(item))

            msg = f"Successfully synced {len(rules)} TaskRules from YardOps API."
            logger.info(msg)
            return True, rules, msg
        except Exception as exc:
            err = f"Failed to sync task rules from YardOps API: {exc}"
            logger.warning(err)
            return False, [], err

    def sync_inventory_containers_records(
        self, existing_spots: Optional[Dict[str, ParkingSpot]] = None
    ) -> Tuple[bool, List[ContainerPlacement], str]:
        """
        Pulls authoritative physical container inventory records from Gate API:
        https://api.smartyard.prosperinfotech.com/gate/api/v1/inventory/containers/records?page=1&pageSize=100&status=All&yardStatus=In%20Yard&includeNullYardLocation=false&sort=date_desc
        Returns: (success, list_of_placements, status_message)
        """
        try:
            url = (
                f"{self.inventory_records_url}?page=1&pageSize=100"
                f"&status=All&yardStatus=In%20Yard&includeNullYardLocation=false&sort=date_desc"
            )
            payload = self.fetch_authenticated_json(url)
            total = payload.get("total", 0) if isinstance(payload, dict) else len(payload)
            items = payload.get("items", []) if isinstance(payload, dict) else payload

            if not isinstance(items, list):
                items = [items]

            # Paginate if more records exist
            if isinstance(payload, dict) and total > len(items):
                max_pages = min(10, (int(total) // 100) + 1)
                for p in range(2, max_pages + 1):
                    p_url = (
                        f"{self.inventory_records_url}?page={p}&pageSize=100"
                        f"&status=All&yardStatus=In%20Yard&includeNullYardLocation=false&sort=date_desc"
                    )
                    try:
                        p_payload = self.fetch_authenticated_json(p_url)
                        p_items = p_payload.get("items", []) if isinstance(p_payload, dict) else p_payload
                        if isinstance(p_items, list):
                            items.extend(p_items)
                    except Exception as p_err:
                        logger.warning("Pagination error on inventory records page %d: %s", p, p_err)
                        break

            placements: List[ContainerPlacement] = []
            seen_containers = set()

            for item in items:
                if not isinstance(item, dict):
                    continue

                container_number = (item.get("containerNo") or item.get("containerNumber") or "").strip().upper()
                if not container_number or container_number in ("STRING", "UNKNOWN", "TEST"):
                    continue

                # Ensure container is currently in yard
                yard_status = str(item.get("yardStatus") or "").strip()
                if yard_status and yard_status.lower() in ("gated out", "out of yard", "gate out", "departed"):
                    continue

                location = (item.get("currentLocation") or item.get("location") or "").strip().upper()
                if not location or location in ("GATE", "UNKNOWN", "STRING-STRING-STRING-STRING"):
                    ys = item.get("yardSlot")
                    if isinstance(ys, dict) and ys.get("block") and ys.get("bay") and ys.get("row"):
                        blk = str(ys.get("block")).upper()
                        row = str(ys.get("row")).upper()
                        bay = str(ys.get("bay")).upper()
                        tr = str(ys.get("tier") or "G").upper()
                        location = f"{blk}-{row}-{bay}-{tr}"
                    else:
                        continue

                if container_number in seen_containers:
                    continue
                seen_containers.add(container_number)

                parts = location.replace(" ", "-").split("-")
                bay = parts[0].upper() if len(parts) > 0 else "B"
                try:
                    stack_num = int(parts[1]) if len(parts) > 1 else 1
                except ValueError:
                    continue
                row_code = parts[2].upper() if len(parts) > 2 else "A"

                raw_tier = item.get("yardSlot", {}).get("tier") if isinstance(item.get("yardSlot"), dict) else None
                if raw_tier is None and len(parts) > 3:
                    raw_tier = parts[3]
                tier = ParkingStackRules.parse_tier_code(raw_tier if raw_tier is not None else 1)

                raw_size = str(item.get("sizeType") or item.get("size") or "").strip().upper()
                if "40" in raw_size:
                    c_size = ContainerSize.FT40
                elif "45" in raw_size:
                    c_size = ContainerSize.FT45
                elif "20" in raw_size:
                    c_size = ContainerSize.FT20
                else:
                    c_size = ContainerSize.FT40 if (stack_num % 2 == 0) else ContainerSize.FT20

                canonical_location = ParkingStackRules.create_location_name(bay, stack_num, row_code, tier)

                if c_size == ContainerSize.FT20:
                    physical_stacks = [stack_num]
                else:
                    try:
                        if stack_num % 2 != 0:
                            logical_st = ParkingStackRules.get_40ft_logical_stack(stack_num)
                        else:
                            logical_st = stack_num
                        physical_stacks = list(ParkingStackRules.get_40ft_physical_stacks(logical_st))
                    except Exception:
                        physical_stacks = [stack_num]

                matched_spots = []
                cells = []
                for physical_stack in physical_stacks:
                    sp = self._find_spot_for_nomenclature(bay, physical_stack, row_code, existing_spots)
                    if sp:
                        matched_spots.append(sp)
                        cells.append(PlacementCell(placement_id="", parking_spot_id=sp.id, tier=tier))

                if not cells:
                    logger.debug("No surveyed parking spot found for inventory record %s at %s", container_number, location)
                    continue

                center_coord = Coordinate(
                    lat=sum(sp.center.lat for sp in matched_spots) / len(matched_spots),
                    lon=sum(sp.center.lon for sp in matched_spots) / len(matched_spots),
                ) if matched_spots else Coordinate(lat=18.9032, lon=73.0468)

                parsed_wt = float(item.get("grossWeightKg") or item.get("weightKg") or 0)
                is_wt_verified = parsed_wt > 0
                effective_wt = parsed_wt if is_wt_verified else (24000.0 if c_size in (ContainerSize.FT40, ContainerSize.FT45) else 18000.0)

                item_c_type = canonicalize_container_type(str(item.get("containerType") or item.get("cargoType") or item.get("status") or "").strip() or None)
                item_m_cat = canonicalize_movement_category(str(item.get("movementCategory") or "").strip() or None)
                item_s_hand = canonicalize_special_handling(str(item.get("specialHandling") or "").strip() or None)

                placement = ContainerPlacement(
                    container_number=container_number,
                    size=c_size,
                    bay=bay,
                    logical_stack=stack_num,
                    row_code=row_code,
                    tier=tier,
                    parking_location=canonical_location or location,
                    weight_kg=effective_wt,
                    cargo_type=(
                        CargoType(str(item.get("cargoType") or "").upper())
                        if str(item.get("cargoType") or "").upper() in CargoType._value2member_map_
                        else CargoType.DRY
                    ),
                    weight_verified=is_wt_verified,
                    cargo_verified=str(item.get("cargoType") or "").upper() in CargoType._value2member_map_,
                    center_point=center_coord,
                    container_type=item_c_type,
                    movement_category=item_m_cat,
                    special_handling=item_s_hand,
                    task_status=str(item.get("taskStatus") or "").strip().upper() or None,
                    is_reservation=False,
                    is_inventory_record=True,
                    cells=cells
                )
                for c in placement.cells:
                    c.placement_id = placement.id

                placements.append(placement)

            self.last_inventory_records_count = len(placements)
            msg = f"Successfully synced {len(placements)} active inventory container records from Gate API."
            logger.info(msg)
            return True, placements, msg
        except Exception as e:
            err_msg = f"Inventory containers records sync failed: {str(e)}"
            logger.warning(err_msg)
            return False, [], err_msg

    @staticmethod
    def _extract_task_records(payload: Any) -> List[Dict[str, Any]]:
        if isinstance(payload, dict):
            if "items" in payload and isinstance(payload["items"], list):
                return payload["items"]
            if "data" in payload:
                if isinstance(payload["data"], list):
                    return payload["data"]
                if isinstance(payload["data"], dict) and isinstance(payload["data"].get("items"), list):
                    return payload["data"]["items"]
                return [payload["data"]]
            return [payload]
        if isinstance(payload, list):
            return payload
        return []

    def _fetch_paginated_tasks(self, base_url: str, page_size: int = 100, max_pages: int = 15) -> List[Dict[str, Any]]:
        parsed = urllib.parse.urlparse(base_url)
        query_params = urllib.parse.parse_qs(parsed.query, keep_blank_values=False)
        query_params.setdefault("view", ["latest"])
        query_params.setdefault("sort", ["-updatedAt"])
        effective_page_size = page_size
        if "pageSize" in query_params and query_params["pageSize"]:
            try:
                # CFS.YardOps caps GET /api/tasks at 100 items per page
                effective_page_size = min(max(1, int(query_params["pageSize"][0])), 100)
            except ValueError:
                effective_page_size = page_size

        all_records: List[Dict[str, Any]] = []
        seen_ids = set()
        for page in range(1, max_pages + 1):
            query_params["page"] = [str(page)]
            query_params["pageSize"] = [str(effective_page_size)]
            page_query = urllib.parse.urlencode(query_params, doseq=True)
            page_url = urllib.parse.urlunparse(parsed._replace(query=page_query))
            payload = self.fetch_authenticated_json(page_url)
            page_items = self._extract_task_records(payload)
            if not page_items:
                break

            added_new = 0
            for item in page_items:
                item_id = item.get("id") or item.get("taskId") if isinstance(item, dict) else None
                dedup_key = str(item_id) if item_id is not None else None
                if dedup_key is not None:
                    if dedup_key in seen_ids:
                        continue
                    seen_ids.add(dedup_key)
                all_records.append(item)
                added_new += 1

            total_count = payload.get("totalCount") if isinstance(payload, dict) else None
            if len(page_items) < effective_page_size or added_new == 0:
                break
            if isinstance(total_count, int) and len(all_records) >= total_count:
                break
        return all_records

    def sync_drop_locations(self, existing_spots: Optional[Dict[str, ParkingSpot]] = None) -> Tuple[bool, List[ContainerPlacement], str]:
        """
        Pulls live container tasks and active placements from:
        https://api.smartyard.prosperinfotech.com/yardops/api/tasks/drop-locations
        Returns: (success, list_of_placements, status_message)
        """
        try:
            url = self.drop_locations_url
            if "drop-locations" in url:
                try:
                    payload = self.fetch_authenticated_json(url)
                    records = self._extract_task_records(payload)
                except Exception:
                    records = self._fetch_paginated_tasks(
                        "https://api.smartyard.prosperinfotech.com/yardops/api/tasks"
                    )
            else:
                records = self._fetch_paginated_tasks(url)
            placements: List[ContainerPlacement] = []
            task_reservations: List[SlotReservation] = []

            now = datetime.now(timezone.utc)

            valid_action_statuses = (
                "COMPLETED", "COMPLETE",
                "IN_PROGRESS", "INPROGRESS", "IN-PROGRESS",
                "IN_REVIEW", "IN-REVIEW",
                "ASSIGNED", "UNASSIGNED", "ARRIVED_AT_PICKUP", "ARRIVED_AT_DROPOFF", "PICKUP_DONE", "WAITING", "ON_HOLD",
                "PENDING", "STARTED", "ACTIVE"
            )
            pending_action_statuses = {
                "IN_PROGRESS", "INPROGRESS", "IN-PROGRESS",
                "IN_REVIEW", "IN-REVIEW",
                "ASSIGNED", "UNASSIGNED", "ARRIVED_AT_PICKUP", "ARRIVED_AT_DROPOFF", "PICKUP_DONE", "WAITING", "ON_HOLD",
                "PENDING", "STARTED", "ACTIVE"
            }

            # Pass 1: Scan for pickup/retrieval tasks so removed containers and vacated spots are tracked
            picked_up_containers = set()
            vacated_source_locations = set()
            seen_containers = set()

            for itm in records:
                if not isinstance(itm, dict):
                    continue
                t_stat = str(itm.get("status") or "COMPLETED").strip().upper()
                if t_stat in ("CANCELLED", "CANCELED", "FAILED", "REJECTED", "ABORTED"):
                    continue
                if t_stat not in valid_action_statuses:
                    continue
                t_type = str(itm.get("type") or itm.get("taskType") or "").strip().upper()
                c_no = str(itm.get("containerNo") or itm.get("containerNumber") or "").strip().upper()
                src = str(itm.get("source") or itm.get("sourceLocation") or "").strip().upper()

                if any(k in t_type for k in ("PICKUP", "RETRIEV", "GATE_OUT", "GATEOUT", "OUTBOUND")):
                    if c_no:
                        picked_up_containers.add(c_no)
                    if src and src != "GATE":
                        vacated_source_locations.add(src)
                elif any(k in t_type for k in ("REHANDLE", "RELOCAT", "MOVE", "SHUFFLE")):
                    if src and src != "GATE":
                        vacated_source_locations.add(src)

            for item in records:
                if not isinstance(item, dict):
                    continue

                # Verify task type: must place or move container at a destination (DROP, REHANDLE, CASCADING, MOVE, etc.)
                task_type = str(item.get("type") or item.get("taskType") or "").strip().upper()
                if task_type:
                    is_valid_type = any(
                        t in task_type for t in ("DROP", "REHANDLE", "CASCADING", "MOVE", "SHUFFLE", "RELOCAT")
                    )
                    if not is_valid_type:
                        continue

                # Verify status:
                # User rule: For REHANDLE as well as DROP, any task having COMPLETED status
                # or IN_PROGRESS (including active in-flight states) with a destination
                # location must be considered as a filled parking location so it is NOT suggested by AI!
                status = str(item.get("status") or "COMPLETED").strip().upper()
                if status in ("CANCELLED", "CANCELED", "FAILED", "REJECTED", "ABORTED"):
                    continue

                if status and status not in valid_action_statuses:
                    continue

                container_number = (item.get("containerNo") or item.get("containerNumber") or "").strip().upper()
                # Tasks API uses "destination", while drop-locations uses "location" or "dropLocation"
                location = (item.get("destination") or item.get("location") or item.get("dropLocation") or "").strip().upper()
                if not location or location == "GATE":
                    continue

                if not container_number:
                    task_id = str(item.get("id") or item.get("taskId") or "UNKNOWN")
                    container_number = f"TASK-{task_id}"

                # If container has been picked up/removed, do not resurrect it from an older drop task
                if container_number in picked_up_containers:
                    logger.debug("Skipping drop task for %s at %s because container was picked up", container_number, location)
                    continue

                # Keep only newest active task placement per container
                if container_number in seen_containers:
                    continue
                seen_containers.add(container_number)

                # Parse nomenclature: e.g. "I-33-A-1", "B-23-E-2", "B-22-F-G"
                parts = location.replace(" ", "-").split("-")
                bay = parts[0].upper() if len(parts) > 0 else "B"
                try:
                    stack_num = int(parts[1]) if len(parts) > 1 else 1
                except ValueError:
                    stack_num = 1
                row_code = parts[2].upper() if len(parts) > 2 else "A"

                raw_tier = item.get("tierNo")
                if raw_tier is None and len(parts) > 3:
                    raw_tier = parts[3]
                tier = ParkingStackRules.parse_tier_code(raw_tier if raw_tier is not None else 1)

                # Determine 20FT vs 40FT: Check explicit containerSize from task first!
                raw_size = str(item.get("containerSize") or item.get("size") or "").strip().upper()
                if "40" in raw_size:
                    c_size = ContainerSize.FT40
                elif "45" in raw_size:
                    c_size = ContainerSize.FT45
                elif "20" in raw_size:
                    c_size = ContainerSize.FT20
                else:
                    exact_size = self.get_container_size(container_number)
                    if exact_size:
                        c_size = exact_size
                    else:
                        c_size = ContainerSize.FT40 if (stack_num % 2 == 0) else ContainerSize.FT20

                canonical_location = ParkingStackRules.create_location_name(bay, stack_num, row_code, tier)

                cycle = item.get("cycle", "IMPORT")

                # Match authoritative logical location to physical surveyed 20FT cells.
                center_coord = Coordinate(lat=18.9032, lon=73.0468)
                cells = []
                if c_size == ContainerSize.FT20:
                    physical_stacks = [stack_num]
                else:
                    # 40FT/45FT locations: handle even logical stack (e.g. 22) or odd stack (e.g. 21)
                    try:
                        if stack_num % 2 != 0:
                            logical_st = ParkingStackRules.get_40ft_logical_stack(stack_num)
                        else:
                            logical_st = stack_num
                        physical_stacks = list(ParkingStackRules.get_40ft_physical_stacks(logical_st))
                    except Exception:
                        physical_stacks = [stack_num]

                matched_spots = []
                for physical_stack in physical_stacks:
                    sp = self._find_spot_for_nomenclature(bay, physical_stack, row_code, existing_spots)
                    if sp:
                        matched_spots.append(sp)
                        cells.append(PlacementCell(placement_id="", parking_spot_id=sp.id, tier=tier))

                is_pending_status = status in pending_action_statuses

                # If all matched physical spots report active_containers == 0:
                # - For COMPLETED tasks: the container was dropped in the past and has since been picked up/vacated,
                #   so do not create a ghost placement.
                # - BUT for UNASSIGNED / IN_PROGRESS tasks: the container has not yet landed physically on the spot,
                #   so active_containers is 0, but this destination is a planned / reserved move and MUST NOT be skipped!
                if not is_pending_status and matched_spots and all(sp.active_containers == 0 for sp in matched_spots):
                    logger.info(
                        "Skipping completed drop task placement for %s at %s because spot reports active_containers == 0 (vacated)",
                        container_number, location
                    )
                    continue

                if matched_spots:
                    center_coord = Coordinate(
                        lat=sum(sp.center.lat for sp in matched_spots) / len(matched_spots),
                        lon=sum(sp.center.lon for sp in matched_spots) / len(matched_spots),
                    )

                # Ensure valid nominal weight so upper tier stacking decisions (H08) are not blocked
                parsed_wt = float(item.get("grossWeightKg") or item.get("weightKg") or item.get("weight") or 0)
                is_wt_verified = parsed_wt > 0
                effective_wt = parsed_wt if is_wt_verified else (24000.0 if c_size in (ContainerSize.FT40, ContainerSize.FT45) else 18000.0)

                item_c_type = canonicalize_container_type(str(item.get("containerType") or item.get("container_type") or item.get("cargoType") or "").strip() or None)
                item_m_cat = canonicalize_movement_category(str(item.get("movementCategory") or item.get("movement_category") or "").strip() or None)
                item_s_hand = canonicalize_special_handling(str(item.get("specialHandling") or item.get("special_handling") or "").strip() or None)

                placement = ContainerPlacement(
                    container_number=container_number,
                    size=c_size,
                    bay=bay,
                    logical_stack=stack_num,
                    row_code=row_code,
                    tier=tier,
                    parking_location=canonical_location or location,
                    weight_kg=effective_wt,
                    cargo_type=(
                        CargoType(str(item.get("cargoType") or item.get("containerType") or "").upper())
                        if str(item.get("cargoType") or item.get("containerType") or "").upper() in CargoType._value2member_map_
                        else CargoType.DRY
                    ),
                    weight_verified=bool(item.get("grossWeightKg") or item.get("weightKg") or item.get("weight")),
                    cargo_verified=str(item.get("cargoType") or item.get("containerType") or "").upper() in CargoType._value2member_map_,
                    hold_verified=str(item.get("holdType") or item.get("holdStatus") or "").upper().replace("_HOLD", "") in HoldType._value2member_map_,
                    hold_type=(
                        HoldType(str(item.get("holdType") or item.get("holdStatus") or "NONE").upper().replace("_HOLD", ""))
                        if str(item.get("holdType") or item.get("holdStatus") or "").upper().replace("_HOLD", "") in HoldType._value2member_map_
                        else HoldType.NONE
                    ),
                    center_point=center_coord,
                    container_type=item_c_type,
                    movement_category=item_m_cat,
                    special_handling=item_s_hand,
                    task_status=status,
                    is_reservation=is_pending_status,
                    cells=cells
                )
                for c in placement.cells:
                    c.placement_id = placement.id

                placements.append(placement)

                # For UNASSIGNED or in-progress tasks, also register an explicit SlotReservation
                if is_pending_status and matched_spots:
                    task_res = SlotReservation(
                        reservation_id=f"task-{container_number}-{tier}",
                        recommendation_id=str(item.get("id") or item.get("taskId") or container_number),
                        parking_location=canonical_location or location,
                        tier=tier,
                        physical_spot_ids=[sp.id for sp in matched_spots],
                        container_number=container_number,
                        size=c_size,
                        expires_at=now + timedelta(days=7)
                    )
                    task_reservations.append(task_res)

            self.last_drop_locations_count = len(placements)
            self.last_reservations = task_reservations
            self.last_sync_time = datetime.now(timezone.utc)
            self.last_error = None
            msg = f"Successfully synced {len(placements)} active container drop locations from SmartYard API."
            return True, placements, msg

        except Exception as e:
            err_msg = f"Drop locations sync failed: {str(e)}"
            logger.warning(err_msg)
            self.last_error = err_msg
            return False, [], err_msg
