from dataclasses import dataclass
from typing import Dict

from BaseClasses import Location

from .Balls import BALL_DISPLAY, BALL_ID, BASE_BALL_ENUMS, EVOLVED_BALL_ENUMS
from .BlueprintPools import BLUEPRINT_POOLS_BY_LEVEL
from .CharHousing import CHAR_HOUSING_HOME_LEVEL_GUESS, CHAR_HOUSING_NONPOOLED
from .Items import ELEVATOR_UPGRADE_COUNT, LAND_EXPANSION_COUNT, building_enum_to_id

# Base game only - DLC entries and DLC-ingredient recipes are filtered out. See GameData.py.
from .GameData import BASE as _game_data

LAND_EXPANSION_LOCATION_BASE_ID = 900500
ELEVATOR_UPGRADE_LOCATION_BASE_ID = 900600

_level_display = {l["enum"]: l["display"] for l in _game_data["levels"]}


class BallXPitLocation(Location):
    game = "Ball x Pit"


@dataclass(frozen=True)
class LocationData:
    code: int


location_table: Dict[str, LocationData] = {}

# Character locations use the exact same name (and even the same numeric id, safe since
# items and locations live in separate namespaces) as their matching item - it's the same
# underlying game action viewed from two sides: your world reaching that vanilla trigger
# sends a check, and receiving the item is what actually grants it. Unlike blueprints below,
# characters keep real names on both sides - there's no sequential "position" to a character
# unlock the way there is for a level's blueprint-discovery order, so positional naming
# wouldn't add any information a real name doesn't already give.
#
# kInfluencer excluded here too - see the matching comment in Items.py. No location either,
# since UnlockCharLocationPatch never intercepts its vanilla (Twitch-driven) unlock trigger.
for _c in _game_data["characters"]:
    if _c["enum"] == "kInfluencer":
        continue
    location_table[f"Character: {_c['display']}"] = LocationData(_c["id"])

# Blueprint locations: items always keep the building's real name (see Items.py), but
# locations are split by category - this is the whole point of the redesign that produced
# this file's current shape (see project memory's "Major design reconsideration" and
# follow-up entries). A location's real building name only tells a player anything useful if
# they already know vanilla's building-to-level mapping by heart; a positional name is
# self-describing to anyone, and directly encodes real sequence info a name never could
# (chain position N literally means "N-1 prerequisites already found").
#
# Pooled blueprints (BLUEPRINT_POOLS_BY_LEVEL, fixed real vanilla per-level composition - no
# more cross-level shuffling): "{level} pooled blueprint #{position}", numbered per level in
# the same order vanilla's own sequential discovery walks that level's list.
blueprint_pool_location_names: Dict[str, str] = {}  # building_enum -> location name
for _level_enum, _buildings in BLUEPRINT_POOLS_BY_LEVEL.items():
    for _i, _building_enum in enumerate(_buildings):
        _loc_name = f"{_level_display[_level_enum]} pooled blueprint #{_i + 1}"
        location_table[_loc_name] = LocationData(building_enum_to_id[_building_enum])
        blueprint_pool_location_names[_building_enum] = _loc_name

# CharHousing-only blueprints (never part of any level's pool - see CharHousing.py):
# "{level} char-housing blueprint #{position}" for the 10 with a wiki-sourced home level
# (position numbered among just the housing buildings guessed for that level), or a single
# dedicated non-level-scoped name for kHovel (Theater/Juggler), whose home level is unknown.
char_housing_location_names: Dict[str, str] = {}  # building_enum -> location name
_char_housing_by_level: Dict[str, list] = {}
for _building_enum in sorted(CHAR_HOUSING_NONPOOLED):
    _level_enum = CHAR_HOUSING_HOME_LEVEL_GUESS.get(_building_enum)
    if _level_enum is not None:
        _char_housing_by_level.setdefault(_level_enum, []).append(_building_enum)

for _level_enum, _buildings in _char_housing_by_level.items():
    for _i, _building_enum in enumerate(_buildings):
        _loc_name = f"{_level_display[_level_enum]} char-housing blueprint #{_i + 1}"
        location_table[_loc_name] = LocationData(building_enum_to_id[_building_enum])
        char_housing_location_names[_building_enum] = _loc_name

for _building_enum in CHAR_HOUSING_NONPOOLED - set(CHAR_HOUSING_HOME_LEVEL_GUESS):
    _loc_name = "Char-housing blueprint (unconfirmed level)"
    location_table[_loc_name] = LocationData(building_enum_to_id[_building_enum])
    char_housing_location_names[_building_enum] = _loc_name

# Every other building (currently just the 7 remaining level-completion Trophies - kMoonIdol
# is deliberately excluded from game_data.json entirely, see BlueprintPools.py) keeps its
# real name on both the item and the location - it's a single one-time reward with an
# already-unambiguous real name, no benefit to renaming it positionally.
_positional_building_enums = set(blueprint_pool_location_names) | set(char_housing_location_names)
for _b in _game_data["buildings"]:
    if _b["enum"] in _positional_building_enums:
        continue
    location_table[f"Blueprint: {_b['display']}"] = LocationData(_b["id"])

for _l in _game_data["levels"]:
    location_table[f"Complete Level: {_l['display']}"] = LocationData(_l["id"])

land_expansion_location_names = []
for _n in range(1, LAND_EXPANSION_COUNT + 1):
    _name = f"Land Expansion #{_n}"
    location_table[_name] = LocationData(LAND_EXPANSION_LOCATION_BASE_ID + _n - 1)
    land_expansion_location_names.append(_name)

# Clicking the elevator to upgrade it stays a completely normal, unmodified gameplay
# action (earn gears from level completions as usual, spend them here as usual) - it's
# just that what you get for doing it is a check into the multiworld instead of the
# vanilla "next biome unlocked" effect. Biome access itself still comes from receiving a
# "Level Access: X" item (see Rules.py) - these locations don't grant that directly.
elevator_upgrade_location_names = []
for _n in range(1, ELEVATOR_UPGRADE_COUNT + 1):
    _name = f"Elevator Upgrade #{_n}"
    location_table[_name] = LocationData(ELEVATOR_UPGRADE_LOCATION_BASE_ID + _n - 1)
    elevator_upgrade_location_names.append(_name)

character_location_names = [
    f"Character: {c['display']}" for c in _game_data["characters"] if c["enum"] != "kInfluencer"
]
complete_level_location_names = [f"Complete Level: {l['display']}" for l in _game_data["levels"]]

# Evosanity locations (see Balls.py and Options.py's Evosanity). Two names rather than one shared
# convention because the two halves are genuinely different actions: an evolved ball is something
# you deliberately construct out of level-3 components, a base ball is something you're simply
# offered and take. Both are encyclopedia entries, which is the framing the option's "all_balls"
# value describes.
#
# ALL 90 stay in location_table unconditionally, even though evosanity defaults to off: AP's data
# package is static per game, so every name a seed might ever use has to be registered here with
# a stable id. Whether a given seed actually USES them is decided in Regions.py, which only adds
# the ones the option asks for. Ids come from game_data.json's frozen 900800+ registry.
evolved_ball_location_names = [
    f"Evolve: {BALL_DISPLAY[_b]}" for _b in EVOLVED_BALL_ENUMS
]
base_ball_location_names = [
    f"Discover Ball: {BALL_DISPLAY[_b]}" for _b in BASE_BALL_ENUMS
]

# location name -> ball enum, so Rules.py can price each location without re-deriving the name.
ball_location_to_enum: Dict[str, str] = {}
for _b in EVOLVED_BALL_ENUMS:
    _loc_name = f"Evolve: {BALL_DISPLAY[_b]}"
    location_table[_loc_name] = LocationData(BALL_ID[_b])
    ball_location_to_enum[_loc_name] = _b

for _b in BASE_BALL_ENUMS:
    _loc_name = f"Discover Ball: {BALL_DISPLAY[_b]}"
    location_table[_loc_name] = LocationData(BALL_ID[_b])
    ball_location_to_enum[_loc_name] = _b

all_ball_location_names = evolved_ball_location_names + base_ball_location_names


def dlc_is_goal(world) -> bool:
    """Whether this seed's goal includes the Ballbylon Rise DLC (all_levels_with_dlc / evosanity_with_dlc)."""
    goal = world.options.goal
    return goal.value in (goal.option_all_levels_with_dlc, goal.option_evosanity_with_dlc)


def active_ball_location_names(world) -> list:
    """
    Which ball locations this seed actually creates, per the evosanity option - plus the DLC's 24
    balls (or its 20 evolutions, for evosanity: evolutions) when the goal includes the DLC. Never
    with a base goal, even with ballbylon_rise on: Leah's call, so a base-goal player is never
    rewarded or chased for DLC balls (4 DLC characters start with one, so they can turn up early).

    The single source of truth for that question: Regions.py uses it to decide what to populate
    and Rules.py to decide what to gate, so the two can't drift into disagreeing (a rule set on a
    location that was never created raises, and a location created without its rule would be
    wrongly reachable from turn one).
    """
    evosanity = world.options.evosanity

    if evosanity == evosanity.option_none:
        return []
    if evosanity == evosanity.option_evolutions:
        active = list(evolved_ball_location_names)
        if dlc_is_goal(world):
            active += dlc_evolved_ball_location_names
        return active
    active = list(all_ball_location_names)
    if dlc_is_goal(world):
        active += dlc_all_ball_location_names
    return active


# ---------------------------------------------------------------------------------------------
# Ballbylon Rise DLC (ballbylon_rise option). Registered unconditionally, like the evosanity
# locations above, because AP's data package is static per game; Regions.py only creates them when
# the option is on. Appended after every base location, so the base table's order is untouched.
# ---------------------------------------------------------------------------------------------
from .Balls import DLC_BALL_DISPLAY, DLC_BALL_ID, DLC_BASE_BALL_ENUMS, DLC_EVOLVED_BALL_ENUMS  # noqa: E402
from .BlueprintPools import DLC_BLUEPRINT_POOLS_BY_LEVEL, DLC_SEED_TROPHY_BUILDING_BY_LEVEL  # noqa: E402
from .GameData import DLC as _dlc_data  # noqa: E402
from .Items import building_enum_to_display  # noqa: E402

# Ids for the DLC elevator's upgrades, in a gap above the base ones (900600-900606).
DLC_ELEVATOR_UPGRADE_LOCATION_BASE_ID = 900620

# The DLC elevator is upgraded 3 times: the chant opens the first DLC level (the mod grants that
# via Progressive Level Access instead), and each upgrade after it opens the next. Confirmed on a
# live save: DLC elevator level 1 with Alleys unlocked.
DLC_ELEVATOR_UPGRADE_COUNT = len(_dlc_data["levels"]) - 1

_level_display.update({l["enum"]: l["display"] for l in _dlc_data["levels"]})

dlc_character_location_names = []
for _c in _dlc_data["characters"]:
    _name = f"Character: {_c['display']}"
    location_table[_name] = LocationData(_c["id"])
    dlc_character_location_names.append(_name)

dlc_blueprint_pool_location_names: Dict[str, str] = {}  # building_enum -> location name
for _level_enum, _buildings in DLC_BLUEPRINT_POOLS_BY_LEVEL.items():
    for _i, _building_enum in enumerate(_buildings):
        _loc_name = f"{_level_display[_level_enum]} pooled blueprint #{_i + 1}"
        location_table[_loc_name] = LocationData(building_enum_to_id[_building_enum])
        dlc_blueprint_pool_location_names[_building_enum] = _loc_name

# Sewers/Alleys/Castle trophies plus the Void Trophy; the Outstretched Trophy is the DLC seed's
# placeholder, so it's no location (see BlueprintPools.py).
dlc_trophy_location_names = []
for _building_enum in DLC_SEED_TROPHY_BUILDING_BY_LEVEL.values():
    _name = f"Blueprint: {building_enum_to_display[_building_enum]}"
    location_table[_name] = LocationData(building_enum_to_id[_building_enum])
    dlc_trophy_location_names.append(_name)

dlc_complete_level_location_names = []
for _l in _dlc_data["levels"]:
    _name = f"Complete Level: {_l['display']}"
    location_table[_name] = LocationData(_l["id"])
    dlc_complete_level_location_names.append(_name)

dlc_elevator_upgrade_location_names = []
for _n in range(1, DLC_ELEVATOR_UPGRADE_COUNT + 1):
    _name = f"DLC Elevator Upgrade #{_n}"
    location_table[_name] = LocationData(DLC_ELEVATOR_UPGRADE_LOCATION_BASE_ID + _n - 1)
    dlc_elevator_upgrade_location_names.append(_name)

# Every DLC location except the balls, which follow their own rule (active_ball_location_names).
# This is exactly the set that gets EXCLUDED when the goal is a base one.
dlc_location_names = (
    dlc_character_location_names
    + list(dlc_blueprint_pool_location_names.values())
    + dlc_trophy_location_names
    + dlc_complete_level_location_names
    + dlc_elevator_upgrade_location_names
)

dlc_evolved_ball_location_names = [f"Evolve: {DLC_BALL_DISPLAY[_b]}" for _b in DLC_EVOLVED_BALL_ENUMS]
dlc_base_ball_location_names = [f"Discover Ball: {DLC_BALL_DISPLAY[_b]}" for _b in DLC_BASE_BALL_ENUMS]
for _b in DLC_EVOLVED_BALL_ENUMS:
    _loc_name = f"Evolve: {DLC_BALL_DISPLAY[_b]}"
    location_table[_loc_name] = LocationData(DLC_BALL_ID[_b])
    ball_location_to_enum[_loc_name] = _b
for _b in DLC_BASE_BALL_ENUMS:
    _loc_name = f"Discover Ball: {DLC_BALL_DISPLAY[_b]}"
    location_table[_loc_name] = LocationData(DLC_BALL_ID[_b])
    ball_location_to_enum[_loc_name] = _b
dlc_all_ball_location_names = dlc_evolved_ball_location_names + dlc_base_ball_location_names
