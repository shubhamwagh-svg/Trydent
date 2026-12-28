"""
CFS SmartYard AI Parking Allocation Agent - Main Entry Point.
Supports:
  1. Development API server mode: python run_agent.py --serve
  2. Offline demo CLI mode: python run_agent.py --cli
  3. Test Suite mode: python run_agent.py --test
"""
import sys
import argparse
from pathlib import Path

# Add project root to path
PROJECT_ROOT = Path(__file__).resolve().parent
if str(PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(PROJECT_ROOT))

def run_test_suite():
    from tests.run_all_tests import main as test_main
    test_main()

def run_cli_agent():
    from engine.models import ContainerInfo, ContainerSize, CargoType, Coordinate, ReachStacker, EquipmentStatus
    from engine.parking_agent import SmartYardAIParkingAgent
    from db.repository import YardOpsRepository
    from config import config

    print("=" * 75)
    print("  CFS SMARTYARD AI PARKING ALLOCATION AGENT (CLI INTERACTIVE MODE)")
    print("=" * 75)

    repo = YardOpsRepository()
    agent = SmartYardAIParkingAgent()

    spots = repo.load_parking_spots_from_csv()
    agent.load_spots(spots)
    placements = repo.load_seed_inventory(spots)
    agent.load_placements(placements)

    # 4 Reach Stackers
    rs1 = ReachStacker(equipment_id="RS-01", name="Kalmar Gloria RS #1 (Gate Buffer)", status=EquipmentStatus.FREE, current_spreader_mode=ContainerSize.FT40, current_coordinate=Coordinate(lat=18.90385, lon=73.04670), assigned_bay="GATE")
    rs2 = ReachStacker(equipment_id="RS-02", name="Sany SRSC45H RS #2 (Central Bay B)", status=EquipmentStatus.FREE, current_spreader_mode=ContainerSize.FT20, current_coordinate=Coordinate(lat=18.90315, lon=73.04690), assigned_bay="BAY-B")
    rs3 = ReachStacker(equipment_id="RS-03", name="Konecranes SMV 4531 RS #3 (North Bay A)", status=EquipmentStatus.FREE, current_spreader_mode=ContainerSize.FT40, current_coordinate=Coordinate(lat=18.90350, lon=73.04720), assigned_bay="BAY-A")
    rs4 = ReachStacker(equipment_id="RS-04", name="Linde Heavy H45 RS #4 (West Rail)", status=EquipmentStatus.BUSY, current_spreader_mode=ContainerSize.FT20, current_coordinate=Coordinate(lat=18.90280, lon=73.04635), assigned_bay="BAY-E")
    agent.load_reach_stackers([rs1, rs2, rs3, rs4])

    print(f"Loaded {len(spots)} physical 20FT surveyed spots from database repository.")
    print(f"Loaded {len(placements)} active container placements.")
    print(f"Loaded 4 active Reach Stackers (RS-01, RS-02, RS-03, RS-04).\n")

    while True:
        try:
            print("-" * 75)
            cont_num = input("Enter Container Number (e.g. MSCU998877) [or 'exit']: ").strip()
            if not cont_num or cont_num.lower() == "exit":
                break

            size_str = input("Enter Container Size (20 or 40): ").strip()
            size = ContainerSize.from_input(size_str if size_str else 20)

            weight_str = input("Enter Gross Weight in kg (default 18500): ").strip()
            weight = float(weight_str) if weight_str else 18500.0

            cargo_str = input("Enter Cargo Type (DRY, REEFER, HAZMAT, EMPTY) [default DRY]: ").strip().upper()
            cargo_type = CargoType(cargo_str) if cargo_str in CargoType._value2member_map_ else CargoType.DRY

            origin_preset = input("Origin location? (1=Gate-In [18.903941, 73.046647], 2=RS-01, 3=Custom): ").strip()
            if origin_preset == "2":
                origin = Coordinate(lat=18.90385, lon=73.04670)
            elif origin_preset == "3":
                lat = float(input("  Latitude: ").strip())
                lon = float(input("  Longitude: ").strip())
                origin = Coordinate(lat=lat, lon=lon)
            else:
                origin = Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon)

            container = ContainerInfo(
                container_number=cont_num,
                size=size,
                cargo_type=cargo_type,
                weight_kg=weight
            )

            print("\n>> AI Agent analyzing 22 Hard Constraints, 20FT/40FT pairing, Reach Stacker selection, and Cost Model...")
            recs = agent.recommend_parking_slot(container, origin_coord=origin, top_k=3)

            if not recs:
                print(">> NO FEASIBLE LOCATION: Slot requirements violate hard constraints or capacity.")
                continue

            best = recs[0]
            print("\n" + "=" * 75)
            print(f"  AI RECOMMENDATION: {best.parking_location}  (Score: {best.score.total_cost}/100)")
            print(f"  Physical Footprint: {', '.join(best.physical_spot_names)} | Tier {best.tier}")
            print(f"  Distance from Origin: {best.distance_meters} meters")
            if best.assigned_stacker:
                print(f"  Dispatched Reach Stacker: {best.assigned_stacker.equipment_id} ({best.assigned_stacker.name}) [Distance: {best.stacker_distance_meters}m]")
            print(f"  Rationale: {best.explanation}")
            print("=" * 75)

            print("\nTop 2-3 Suggested Slots:")
            print(f"{'Rank':<5} {'Location':<12} {'Tier':<6} {'Distance':<10} {'Cost':<8} {'Stacker':<10} {'Notes'}")
            print("-" * 75)
            for idx, c in enumerate(recs, 1):
                notes = "BEST (#1)" if c.is_recommended else ("NEAREST" if c.is_nearest else "")
                st_id = c.assigned_stacker.equipment_id if c.assigned_stacker else "Auto"
                print(f"{idx:<5} {c.parking_location:<12} {c.tier:<6} {c.distance_meters:<10} {c.score.total_cost:<8} {st_id:<10} {notes}")

            print("\n")
        except Exception as e:
            print(f"Error during allocation: {e}")

def run_server():
    import uvicorn
    from config import config

    print("=" * 75)
    print("  STARTING CFS SMARTYARD AI PARKING ALLOCATION AGENT SERVER")
    print("=" * 75)
    print(f">> Interactive Web Dashboard: http://localhost:{config.server_port}/dashboard")
    print(f">> Swagger / OpenAPI Specs:   http://localhost:{config.server_port}/docs")
    print(f">> Health Check:              http://localhost:{config.server_port}/health")
    print("=" * 75)

    uvicorn.run("api.server:app", host=config.server_host, port=config.server_port, reload=False)

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="CFS SmartYard AI Parking Allocation Agent")
    parser.add_argument("--cli", action="store_true", help="Run interactive CLI agent")
    parser.add_argument("--test", action="store_true", help="Run automated test suite")
    parser.add_argument("--serve", "--server", action="store_true", help="Run FastAPI server and web dashboard (default)")

    args = parser.parse_args()

    if args.test:
        run_test_suite()
    elif args.cli:
        run_cli_agent()
    else:
        run_server()
