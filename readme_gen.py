"""Generated numbers for README.src.md (called by libs-Tools/readme-forge/forge_readme.py as {{gen <name>}}).

README schema v4.1 rule 4: a number the page quotes is read from the code, so the store page shows what the DLL ships with.
Copied from Away from Home's readme_gen.py (2026-12-13) and cut to this mod: the defaults and ranges of the settings in
Configuration/QuestConfig.cs and QuestConfig.Treasure.cs (Synced(...) and Local(...) entries), and the constants they point at (KillRules.cs, GiverMarks.cs,
OutsideQuests.cs) or that the page quotes (Quests/Treasure: the guardians' delay, the reach to open a chest, the pause between blows, the number of levels).
A number that cannot be found stops the forge.
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))


def _read(*parts):
    with open(os.path.join(HERE, *parts), encoding="utf-8-sig") as fh:
        return fh.read()


def _const(cls_file, name):
    m = re.search(r"\b(?:const|static readonly)\s+\w+\s+%s\s*=\s*(-?[\d.]+)[fd]?\s*;" % re.escape(name), _read(*cls_file))
    if not m:
        raise SystemExit(f"readme_gen: no constant {name} in {'/'.join(cls_file)}")
    return float(m.group(1))


CONSTANTS = {
    "KillRules.DefaultRange": ("Quests", "Server", "KillRules.cs"),
    "KillRules.DefaultWait": ("Quests", "Server", "KillRules.cs"),
    "GiverReach.DefaultRange": ('Quests', 'Server', 'GiverMarks.cs'),
    "OutsideLimits.DefaultCoinCeiling": ('Quests', 'Server', 'OutsideQuests.cs'),
    "GiverReach.MinRange": ("Quests", "Server", "GiverMarks.cs"),
    "GiverReach.MaxRange": ("Quests", "Server", "GiverMarks.cs"),
    # the treasure maps (milestone 5): the settings' own defaults are plain numbers in QuestConfig.Treasure.cs; these are the rules that are not settings
    "TreasureRules.GuardianDelaySeconds": ("Quests", "Treasure", "TreasureRules.cs"),
    "TreasureBook.OpenReach": ("Quests", "Treasure", "TreasureBook.cs"),
    "TreasureBook.DigPause": ("Quests", "Treasure", "TreasureBook.cs"),
    "TreasureRules.Levels": ("Quests", "Treasure", "TreasureRules.cs"),
}


def _entry(key):
    """(default, low, high) of the setting with this key; low/high are None when it has no range."""
    folder = os.path.join(HERE, "Configuration")
    src = "\n".join(_read("Configuration", f) for f in sorted(os.listdir(folder)) if f.startswith("QuestConfig") and f.endswith(".cs"))
    m = re.search(r'(?:Synced|Local)\(config,\s*(?:"[^"]+"|\w+),\s*"%s",\s*([^,]+?),\s*"' % re.escape(key), src)
    if not m:
        raise SystemExit(f"readme_gen: no setting {key!r} in Configuration/QuestConfig.cs")
    raw = re.sub(r"^\(\w+\)", "", m.group(1).strip())
    if re.fullmatch(r"-?[\d.]+f?", raw):
        value = float(raw.rstrip("f"))
    elif raw in CONSTANTS:
        value = _const(CONSTANTS[raw], raw.split(".", 1)[1])
    else:
        raise SystemExit(f"readme_gen: the default of {key!r} is {raw!r}, which this file cannot read")
    tail = src[m.end(): m.end() + 900]
    stop = re.search(r"\);\s*$", tail, re.M)
    r = re.search(r"AcceptableValueRange<\w+>\(\s*(-?[\d.]+)f?\s*,\s*(-?[\d.]+)f?\s*\)", tail[: stop.end()] if stop else tail)
    if not r:
        c = re.search(r"AcceptableValueRange<\w+>\(\s*([\w.]+)\s*,\s*([\w.]+)\s*\)", tail[: stop.end()] if stop else tail)
        if c and c.group(1) in CONSTANTS and c.group(2) in CONSTANTS:
            lo = _const(CONSTANTS[c.group(1)], c.group(1).split(".", 1)[1]); hi = _const(CONSTANTS[c.group(2)], c.group(2).split(".", 1)[1])
            return value, lo, hi
        if c:
            raise SystemExit(f"readme_gen: the range of {key!r} is {c.group(1)}..{c.group(2)}, which this file cannot read")
    return value, (float(r.group(1)) if r else None), (float(r.group(2)) if r else None)


def _n(value):
    return f"{int(value):,}" if value == int(value) else f"{value:g}"


def _with_range(key, unit):
    value, low, high = _entry(key)
    u = f" {unit}" if unit else ""
    return f"{_n(value)}{u}" + (f", {_n(low)} to {_n(high)}" if low is not None else "")


def kill_range(forge):
    return f"{_n(_entry('Kill Credit Range')[0])} m"


def kill_range_full(forge):
    return _with_range("Kill Credit Range", "m")


def kill_wait(forge):
    return f"{_n(_entry('Kill Wait Seconds')[0])} s"


def kill_wait_full(forge):
    return _with_range("Kill Wait Seconds", "s")


def pin_size_full(forge):
    return _with_range("Pinned Quests Size", "")


def pin_opacity(forge):
    return _n(_entry("Pinned Quests Opacity")[0])


def giver_range(forge):
    return f"{_n(_entry('Giver Range')[0])} m"


def giver_range_full(forge):
    return _with_range("Giver Range", "m")


def outside_coin_ceiling_full(forge):
    return _with_range("Outside Quest Coin Ceiling", "coins")


# ---- the treasure maps (milestone 5): Configuration/QuestConfig.Treasure.cs and the rules in Quests/Treasure -----------------------------------------

def _const_named(key):
    return _const(CONSTANTS[key], key.split(".", 1)[1])


def treasure_levels(forge):
    return _n(_const_named("TreasureRules.Levels"))


def guardian_delay(forge):
    return f"{_n(_const_named('TreasureRules.GuardianDelaySeconds'))} seconds"


def chest_open_reach(forge):
    return f"{_n(_const_named('TreasureBook.OpenReach'))} m"


def dig_pause(forge):
    return f"{_n(_const_named('TreasureBook.DigPause'))} seconds"


def treasure_drop(forge):
    return f"{_n(_entry('Map Drop Chance Percent')[0])} percent"


def treasure_boss(forge):
    return f"{_n(_entry('Boss Map Drop Chance Percent')[0])} percent"


def treasure_drop_full(forge):
    return _with_range("Map Drop Chance Percent", "percent")


def treasure_boss_full(forge):
    return _with_range("Boss Map Drop Chance Percent", "percent")


def dig_distance(forge):
    return f"{_n(_entry('Dig Distance')[0])} m"


def dig_distance_full(forge):
    return _with_range("Dig Distance", "m")


def dig_blows(forge):
    return _n(_entry("Dig Blows")[0])


def dig_blows_full(forge):
    return _with_range("Dig Blows", "")


def chest_minutes(forge):
    return f"{_n(_entry('Chest Lifetime Minutes')[0])} minutes"


def chest_minutes_full(forge):
    return _with_range("Chest Lifetime Minutes", "minutes")


def guardian_scale_full(forge):
    return _with_range("Guardian Scale", "")


def lock_level_full(forge):
    return _with_range("Guardians Lock Chest To Level", "")


def loot_scale_full(forge):
    return _with_range("Loot Scale", "")


def start_clear(forge):
    return f"{_n(_entry('Spot Start Clearance')[0])} m"


def start_clear_full(forge):
    return _with_range("Spot Start Clearance", "m")


def building_clear(forge):
    return f"{_n(_entry('Spot Building Clearance')[0])} m"


def building_clear_full(forge):
    return _with_range("Spot Building Clearance", "m")


def search_tries_full(forge):
    return _with_range("Spot Search Tries", "")
