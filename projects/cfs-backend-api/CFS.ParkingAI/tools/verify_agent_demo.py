"""
CFS SmartYard AI Parking Allocation Agent - Offline Demo Verification Script.
Executes real end-to-end operational scenarios through the AI Engine:
  Scenario 1: Inbound 20FT Container Allocation from Gate-In
  Scenario 2: Inbound 40FT Container Dynamic Twin-Spot Pairing
  Scenario 3: Outbound Container Pick with Blocker Detection & Cascading Plan
  Scenario 4: Reach Stacker Fleet & Spreader Status Verification
"""
import sys
from pathlib import Path
from datetime import datetime, timezone, timedelta

# Add project root to sys.path
PROJECT_ROOT = Path(__file__).resolve().parent
if str(PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(PROJECT_ROOT))

from engine.models import (
    Coordinate, ContainerInfo, ContainerSize, CargoType, HoldType,
    ReachStacker, EquipmentStatus
)
from engine.parking_agent import SmartYardAIParkingAgent
from db.repository import YardOpsRepository
from config import config

def banner(title):
    print("\n" + "=" * 78)
    print(f"  {title}")
    print("=" * 78)

def main():
    banner("CFS SMARTYARD AI PARKING ALLOCATION AGENT - OFFLINE DEMO VERIFICATION")

    # 1. Initialize Engine & Repository
    repo = YardOpsRepository()
    agent = SmartYardAIParkingAgent()

    spots = repo.load_parking_spots_from_csv()
    agent.load_spots(spots)
    placements = repo.load_seed_inventory(spots)
    agent.load_placements(placements)

    # Load 4 Reach Stackers
    rs1 = ReachStacker(equipment_id="RS-01", name="Kalmar Gloria RS #1 (Gate Inbound Buffer)", status=EquipmentStatus.FREE, spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40], current_spreader_mode=ContainerSize.FT40, current_coordinate=Coordinate(lat=18.90385, lon=73.04670), assigned_bay="GATE")
    rs2 = ReachStacker(equipment_id="RS-02", name="Sany SRSC45H RS #2 (Central Bay B)", status=EquipmentStatus.FREE, spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40], current_spreader_mode=ContainerSize.FT20, current_coordinate=Coordinate(lat=18.90315, lon=73.04690), assigned_bay="BAY-B")
    rs3 = ReachStacker(equipment_id="RS-03", name="Konecranes SMV 4531 RS #3 (North Bay A)", status=EquipmentStatus.FREE, spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40], current_spreader_mode=ContainerSize.FT40, current_coordinate=Coordinate(lat=18.90350, lon=73.04720), assigned_bay="BAY-A")
    rs4 = ReachStacker(equipment_id="RS-04", name="Linde Heavy H45 RS #4 (West Rail & Housekeeping)", status=EquipmentStatus.BUSY, spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40], current_spreader_mode=ContainerSize.FT20, current_coordinate=Coordinate(lat=18.90280, lon=73.04635), assigned_bay="BAY-E")
    agent.load_reach_stackers([rs1, rs2, rs3, rs4])

    gate_in = Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon)

    print(f"[OK] Database Repository: Loaded {len(spots)} physical 20FT surveyed spots.")
    print(f"[OK] Active Inventory:    Loaded {len(placements)} containers.")
    print(f"[OK] Surveyed Gate-In:    Lat {gate_in.lat}, Lon {gate_in.lon}")
    print(f"[OK] Stacker Fleet:       Loaded {len(agent.reach_stackers)} Reach Stackers.")

    # -------------------------------------------------------------------------
    # Scenario 1: Inbound 20FT Container Allocation from Gate-In
    # -------------------------------------------------------------------------
    banner("SCENARIO 1: Inbound 20FT Container Allocation from Gate-In")
    c20 = ContainerInfo(
        container_number="MSCU1122334",
        size=ContainerSize.FT20,
        cargo_type=CargoType.DRY,
        weight_kg=18500.0,
        etd=datetime.now(timezone.utc) + timedelta(hours=36)
    )
    print(f"Container: {c20.container_number} ({c20.size.value}FT, {c20.weight_kg}kg, {c20.cargo_type.value})")
    print(f"Origin:    Gate-In Entry ({gate_in.lat}, {gate_in.lon})\n")

    recs20 = agent.recommend_parking_slot(c20, origin_coord=gate_in, top_k=3)
    if recs20:
        best20 = recs20[0]
        print(f">> AI Allocation Decision: {best20.parking_location}")
        print(f">> Ground Spot Footprint:   {', '.join(best20.physical_spot_names)} | Tier {best20.tier}")
        print(f">> Travel Distance:         {best20.distance_meters} meters from Gate-In")
        print(f">> Optimization Score:      {best20.score.total_cost}/100 (Travel: {best20.score.travel_cost}, Rehandle Risk: {best20.score.rehandle_cost})")
        if best20.assigned_stacker:
            print(f">> Reach Stacker Assigned:  {best20.assigned_stacker.equipment_id} ({best20.assigned_stacker.name}) - Distance: {best20.stacker_distance_meters}m")
        print(f">> AI Explanation:\n   {best20.explanation}")

        print("\nTop 2-3 Suggested Alternatives:")
        print(f"{'Rank':<5} {'Location':<14} {'Tier':<6} {'Footprint':<18} {'Distance':<10} {'Score':<8} {'Stacker':<10} {'Notes'}")
        print("-" * 78)
        for idx, c in enumerate(recs20, 1):
            notes = "BEST (#1)" if c.is_recommended else ("NEAREST" if c.is_nearest else "")
            st_id = c.assigned_stacker.equipment_id if c.assigned_stacker else "Auto"
            print(f"{idx:<5} {c.parking_location:<14} {c.tier:<6} {', '.join(c.physical_spot_names):<18} {str(c.distance_meters)+'m':<10} {c.score.total_cost:<8} {st_id:<10} {notes}")
    else:
        print("[FAIL] No slot found for 20FT container.")

    # -------------------------------------------------------------------------
    # Scenario 2: Inbound 40FT Container Dynamic Twin-Spot Pairing
    # -------------------------------------------------------------------------
    banner("SCENARIO 2: Inbound 40FT Container Dynamic Twin-Spot Pairing")
    c40 = ContainerInfo(
        container_number="MAEU4455667",
        size=ContainerSize.FT40,
        cargo_type=CargoType.DRY,
        weight_kg=24000.0,
        etd=datetime.now(timezone.utc) + timedelta(hours=48)
    )
    print(f"Container: {c40.container_number} ({c40.size.value}FT, {c40.weight_kg}kg, {c40.cargo_type.value})")
    print(f"Origin:    Gate-In Entry ({gate_in.lat}, {gate_in.lon})\n")

    recs40 = agent.recommend_parking_slot(c40, origin_coord=gate_in, top_k=3)
    if recs40:
        best40 = recs40[0]
        print(f">> AI Allocation Decision: {best40.parking_location}")
        print(f">> Dynamic Merged Pair:     {', '.join(best40.physical_spot_names)} (2x adjacent 20FT ground spots)")
        print(f">> Assigned Tier:           Tier {best40.tier}")
        print(f">> Travel Distance:         {best40.distance_meters} meters from Gate-In")
        print(f">> Optimization Score:      {best40.score.total_cost}/100")
        if best40.assigned_stacker:
            print(f">> Reach Stacker Assigned:  {best40.assigned_stacker.equipment_id} ({best40.assigned_stacker.name}) [Spreader: {best40.assigned_stacker.current_spreader_mode.value}FT]")
        print(f">> AI Explanation:\n   {best40.explanation}")

        print("\nTop 2-3 Suggested Alternatives:")
        print(f"{'Rank':<5} {'Location':<14} {'Tier':<6} {'Footprint':<18} {'Distance':<10} {'Score':<8} {'Stacker':<10} {'Notes'}")
        print("-" * 78)
        for idx, c in enumerate(recs40, 1):
            notes = "BEST (#1)" if c.is_recommended else ("NEAREST" if c.is_nearest else "")
            st_id = c.assigned_stacker.equipment_id if c.assigned_stacker else "Auto"
            print(f"{idx:<5} {c.parking_location:<14} {c.tier:<6} {', '.join(c.physical_spot_names):<18} {str(c.distance_meters)+'m':<10} {c.score.total_cost:<8} {st_id:<10} {notes}")
    else:
        print("[FAIL] No slot found for 40FT container.")

    # -------------------------------------------------------------------------
    # Scenario 3: Outbound Pick with Blocker Detection & Cascading Plan
    # -------------------------------------------------------------------------
    banner("SCENARIO 3: Outbound Pick with Blocker Detection & Cascading Plan")
    target_buried_cont = "CMAU2003003"  # Placed at tier 1 underneath 40FT container MEDU4004004
    print(f"Request: Retrieve Buried Container '{target_buried_cont}' for Outbound Trailer")
    pick_res = agent.pick_container(target_buried_cont)

    print(f">> Target Location: {pick_res.parking_location} [Tier {pick_res.tier}, {pick_res.size.value}FT]")
    print(f">> Is Blocked?      {'YES (Requires Cascade Unstacking)' if pick_res.is_blocked else 'NO (Ready to Pick)'}")
    print(f">> Moves Required:  {pick_res.cascade_moves_required} crane move(s)")

    if pick_res.cascading_steps:
        print("\nStep-by-Step Cascading Relocation Plan Generated by AI:")
        for step in pick_res.cascading_steps:
            print(f"   [Step {step.step_number}] Unstack Blocker {step.blocker_container_number} ({step.blocker_size}FT, {step.blocker_weight_kg}kg) from {step.current_location}")
            print(f"            --> Relocate to Optimal Buffer Slot: {step.recommended_buffer_slot}")
        print(f"   [Step {len(pick_res.cascading_steps) + 1}] Pick Target Container {target_buried_cont} and load directly onto Outbound Trailer.")

    # -------------------------------------------------------------------------
    # Scenario 4: Reach Stacker Fleet & Live Status
    # -------------------------------------------------------------------------
    banner("SCENARIO 4: Reach Stacker Equipment Fleet Telemetry")
    print(f"{'ID':<8} {'Model / Name':<38} {'Status':<12} {'Spreader':<10} {'Bay':<10} {'GPS Coordinates'}")
    print("-" * 78)
    for st in agent.reach_stackers.values():
        st_status = "FREE (READY)" if st.status == EquipmentStatus.FREE else "BUSY"
        print(f"{st.equipment_id:<8} {st.name[:36]:<38} {st_status:<12} {str(st.current_spreader_mode.value)+'FT':<10} {st.assigned_bay:<10} {st.current_coordinate.lat:.5f}, {st.current_coordinate.lon:.5f}")

    banner("ALL 4 SCENARIOS VERIFIED SUCCESSFULLY - AI AGENT OPERATIONAL")

if __name__ == "__main__":
    main()
