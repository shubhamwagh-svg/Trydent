"""
Unified Test Runner for CFS SmartYard AI Parking Allocation Agent.
Executes all unit tests and scenarios, printing a formatted test report.
"""
import sys
import os
import unittest
from pathlib import Path

# Add project root to sys.path
PROJECT_ROOT = Path(__file__).resolve().parent.parent
if str(PROJECT_ROOT) not in sys.path:
    sys.path.insert(0, str(PROJECT_ROOT))

def main():
    print("=" * 70)
    print("  CFS SMARTYARD AI PARKING ALLOCATION AGENT - TEST SUITE")
    print("=" * 70)

    loader = unittest.TestLoader()
    suite = unittest.TestSuite()

    # Discover tests in current directory
    test_files = [
        "test_stack_rules",
        "test_hard_constraints",
        "test_ai_agent_scenarios",
        "test_user_sketch_scenarios",
        "test_stacker_and_sync",
        "test_production_constraints",
        "test_security",
        "test_gate_repository",
        "test_unified_plan_and_shuffling",
        "test_live_conditions_and_rules",
        "test_gate_in_refresh_and_reservations"
    ]

    for tf in test_files:
        module = __import__(f"tests.{tf}", fromlist=[tf])
        suite.addTests(loader.loadTestsFromModule(module))

    runner = unittest.TextTestRunner(verbosity=2)
    result = runner.run(suite)

    print("\n" + "=" * 70)
    print(f"  TESTS RUN: {result.testsRun}")
    print(f"  SUCCESSES: {result.testsRun - len(result.failures) - len(result.errors)}")
    print(f"  FAILURES:  {len(result.failures)}")
    print(f"  ERRORS:    {len(result.errors)}")
    print("=" * 70)

    sys.exit(0 if result.wasSuccessful() else 1)

if __name__ == "__main__":
    main()
