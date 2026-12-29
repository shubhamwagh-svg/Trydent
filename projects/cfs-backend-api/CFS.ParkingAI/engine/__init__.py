"""
CFS SmartYard AI Parking Allocation Engine Package.
"""
from .models import (
    ContainerSize, CargoType, HoldType, Coordinate, ContainerInfo,
    ParkingSpot, ContainerPlacement, PlacementCell, SlotReservation,
    RecommendationCandidate, CandidateScoreBreakdown, PickResult,
    CANONICAL_CONTAINER_TYPES, CANONICAL_MOVEMENT_CATEGORIES, CANONICAL_SPECIAL_HANDLING
)
from .rule_evaluator import (
    TaskRuleModel, RuleEvaluator,
    canonicalize_container_type, canonicalize_movement_category, canonicalize_special_handling
)
from .stack_rules import ParkingStackRules, StackRulesError
from .hard_constraints import HardConstraintEvaluator
from .cost_model import CostModelCalculator
from .cascade_planner import CascadePlanner
from .parking_agent import SmartYardAIParkingAgent

__all__ = [
    "ContainerSize",
    "CargoType",
    "HoldType",
    "Coordinate",
    "ContainerInfo",
    "ParkingSpot",
    "ContainerPlacement",
    "PlacementCell",
    "SlotReservation",
    "RecommendationCandidate",
    "CandidateScoreBreakdown",
    "PickResult",
    "ParkingStackRules",
    "StackRulesError",
    "HardConstraintEvaluator",
    "CostModelCalculator",
    "CascadePlanner",
    "SmartYardAIParkingAgent",
    "CANONICAL_CONTAINER_TYPES",
    "CANONICAL_MOVEMENT_CATEGORIES",
    "CANONICAL_SPECIAL_HANDLING",
    "TaskRuleModel",
    "RuleEvaluator",
    "canonicalize_container_type",
    "canonicalize_movement_category",
    "canonicalize_special_handling",
]
