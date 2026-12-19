"""Tunable data for the Catts Craptastic Mod Pack generator.

Edit this file, re-run generate.py, and copy the Mods folder to your game.
Vanilla names below are what 7DTD 1.x-3.x ship with; when generate.py is given
--game it checks every name against your install and skips anything missing.
"""

MOD_NAME = "CattsCraptasticModPack"
MAX_TIER = 70

# ---------------------------------------------------------------------------
# Bosses
# ---------------------------------------------------------------------------
# Grade = difficulty bracket. A boss quest of tier T uses the grade whose
# range contains T. hp/dmg are perc_add on top of the base zombie
# (hp 7.0 == +700% == 8x health).
BOSS_GRADES = [
    # grade, min tier, max tier, hp, dmg, resist, size, minions, minion hp, xp
    dict(grade=0, tmin=1, tmax=6, hp=3.0, dmg=0.25, resist=10, size=1.20, minions=2, minion_hp=0.5, xp=1500),
    dict(grade=1, tmin=7, tmax=15, hp=7.0, dmg=0.50, resist=15, size=1.30, minions=3, minion_hp=1.0, xp=4000),
    dict(grade=2, tmin=16, tmax=30, hp=14.0, dmg=1.00, resist=20, size=1.40, minions=4, minion_hp=2.0, xp=9000),
    dict(grade=3, tmin=31, tmax=45, hp=24.0, dmg=1.50, resist=25, size=1.50, minions=5, minion_hp=3.5, xp=18000),
    dict(grade=4, tmin=46, tmax=60, hp=39.0, dmg=2.00, resist=30, size=1.60, minions=6, minion_hp=5.0, xp=30000),
    dict(grade=5, tmin=61, tmax=70, hp=59.0, dmg=3.00, resist=40, size=1.75, minions=8, minion_hp=8.0, xp=50000),
]

# key, vanilla base entity, display name, minion base entity
BOSSES = [
    ("Butcher", "zombieWight", "The Butcher", "zombieWight"),
    ("RiotWarden", "zombieFatCop", "Riot Warden", "zombieFatCop"),
    ("Detonator", "zombieDemolition", "The Detonator", "zombieSoldier"),
    ("IronSergeant", "zombieSoldier", "Iron Sergeant", "zombieSoldier"),
    ("Abomination", "zombieMutated", "The Abomination", "zombieMutated"),
    ("Widowmaker", "zombieSpider", "Widowmaker", "zombieSpider"),
    ("RoadKing", "zombieBiker", "Road King", "zombieBiker"),
    ("PatientZero", "zombieLab", "Patient Zero", "zombieLab"),
]

# ---------------------------------------------------------------------------
# Quests
# ---------------------------------------------------------------------------
# High tiers reuse vanilla POIs (the Harmony patch remaps tier 7+ POI lookups
# onto vanilla tiers), so difficulty comes from extra spawns + rewards.
REWARD_SCALE_PER_TIER = 0.15      # +15% XP / coin rewards per tier above vanilla max
EXTRA_SPAWNS_EVERY_N_TIERS = 8    # tier 7+ quests spawn 1 extra minion per N tiers
BOSS_QUEST_MIN_TIER = 2           # first tier that offers a boss hunt
VANILLA_MAX_POI_TIER = 6          # highest POI tier the game has
HIGH_TIER_POI_TIERS = [4, 5, 6, 5, 6, 6]  # POI tiers that tier 7+ quests cycle through
SPAWN_MULT_PER_TIER = 0.03        # sleeper count +3% per tier above vanilla max ...
SPAWN_MULT_MAX = 3.0              # ... up to 3x
GAMESTAGE_BONUS_PER_TIER = 6      # sleepers spawn as if your gamestage were higher
PRESTIGE_KITS_PER_BOSS = [(1, 0), (16, 1), (46, 2)]  # (from tier, kits)

# ---------------------------------------------------------------------------
# Weapons: new variants built on vanilla weapons.
# Effects are perc_add unless the value is a tuple (operation, value).
# ---------------------------------------------------------------------------
WEAPONS = [
    dict(name="ascGunMGRipper", base="gunMGT1AK47", display="Ripper SMG",
         desc="Shreds at close range. Huge fire rate, light hits.", tint="ff5a3c",
         fx={"RoundsPerMinute": 0.45, "EntityDamage": -0.20, "SpreadDegreesHorizontal": 0.25},
         cost={"resourceForgedSteel": 20, "resourceMechanicalParts": 8, "resourceSpring": 6}),
    dict(name="ascGunARMarksman", base="gunMGT2TacticalAR", display="Marksman DMR",
         desc="Precise designated marksman rifle.", tint="3cb4ff",
         fx={"EntityDamage": 0.35, "RoundsPerMinute": -0.40, "SpreadDegreesHorizontal": -0.50,
             "SpreadDegreesVertical": -0.50},
         cost={"resourceForgedSteel": 25, "resourceMechanicalParts": 10, "resourceScrapPolymers": 10}),
    dict(name="ascGunLMGHellfire", base="gunMGT3M60", display="Hellfire LMG",
         desc="Belt-fed suppression with an oversized drum.", tint="ff8c00",
         fx={"MagazineSize": 0.80, "ReloadSpeedMultiplier": -0.25, "EntityDamage": 0.10},
         cost={"resourceForgedSteel": 40, "resourceMechanicalParts": 15, "resourceSpring": 10}),
    dict(name="ascGunPistolMachine", base="gunHandgunT1Pistol", display="Machine Pistol",
         desc="A pistol that thinks it is an SMG.", tint="b4ff3c",
         fx={"RoundsPerMinute": 0.80, "MagazineSize": 0.50, "EntityDamage": -0.15},
         cost={"resourceForgedIron": 20, "resourceMechanicalParts": 6, "resourceSpring": 4}),
    dict(name="ascGunRevolverHandCannon", base="gunHandgunT2Magnum44", display="Hand Cannon",
         desc="Massive revolver. Massive recoil.", tint="c8a050",
         fx={"EntityDamage": 0.45, "DismemberChance": 0.25, "ReloadSpeedMultiplier": -0.15},
         cost={"resourceForgedSteel": 15, "resourceMechanicalParts": 8}),
    dict(name="ascGunShotgunSlugger", base="gunShotgunT2PumpShotgun", display="Slugger",
         desc="Tight-choke pump shotgun with long reach.", tint="9696ff",
         fx={"MaxRange": 0.60, "SpreadDegreesHorizontal": -0.45, "SpreadDegreesVertical": -0.45,
             "EntityDamage": 0.10},
         cost={"resourceForgedSteel": 20, "resourceMechanicalParts": 8, "resourceSpring": 4}),
    dict(name="ascGunShotgunDragon", base="gunShotgunT3AutoShotgun", display="Dragon Auto-Shotgun",
         desc="Automatic shotgun with a deep magazine.", tint="ff3c96",
         fx={"MagazineSize": 0.60, "RoundsPerMinute": 0.20, "EntityDamage": 0.10},
         cost={"resourceForgedSteel": 35, "resourceMechanicalParts": 14, "resourceSpring": 8}),
    dict(name="ascGunSniperAntiMateriel", base="gunRifleT3SniperRifle", display="Anti-Materiel Rifle",
         desc="Built to stop vehicles. Works on bosses too.", tint="5a5a5a",
         fx={"EntityDamage": 0.80, "BlockDamage": 1.00, "RoundsPerMinute": -0.35,
             "ReloadSpeedMultiplier": -0.30},
         cost={"resourceForgedSteel": 45, "resourceMechanicalParts": 18, "resourceScrapPolymers": 15}),
    dict(name="ascGunRifleFrontier", base="gunRifleT2LeverActionRifle", display="Frontier Rifle",
         desc="Fast-cycling lever gun.", tint="a0643c",
         fx={"RoundsPerMinute": 0.35, "ReloadSpeedMultiplier": 0.25},
         cost={"resourceForgedIron": 25, "resourceMechanicalParts": 8}),
    dict(name="ascGunBowPredator", base="gunBowT3CompoundBow", display="Predator Bow",
         desc="Heavy draw weight, silent and lethal.", tint="3c8c3c",
         fx={"EntityDamage": 0.40, "DismemberChance": 0.20},
         cost={"resourceForgedSteel": 15, "resourceScrapPolymers": 12}),
    dict(name="ascMeleeWarhammer", base="meleeWpnSledgeT3SteelSledgehammer", display="Warhammer",
         desc="Two-handed crusher.", tint="787896",
         fx={"EntityDamage": 0.35, "StaminaLoss": 0.20, "AttacksPerMinute": -0.10},
         cost={"resourceForgedSteel": 30, "resourceLeather": 6}),
    dict(name="ascMeleeKatana", base="meleeWpnBladeT3Machete", display="Katana",
         desc="Quick, clean cuts.", tint="e6e6ff",
         fx={"AttacksPerMinute": 0.25, "DismemberChance": 0.35, "EntityDamage": 0.10},
         cost={"resourceForgedSteel": 25, "resourceLeather": 4}),
    dict(name="ascMeleeMace", base="meleeWpnClubT3SteelClub", display="Flanged Mace",
         desc="Steel flanges, steel results.", tint="b4b4b4",
         fx={"EntityDamage": 0.25, "StaminaLoss": -0.10},
         cost={"resourceForgedSteel": 25, "resourceLeather": 4}),
    dict(name="ascMeleeHalberd", base="meleeWpnSpearT3SteelSpear", display="Halberd",
         desc="Reach and weight in one pole.", tint="8c6e46",
         fx={"EntityDamage": 0.30, "MaxRange": 0.25, "AttacksPerMinute": -0.10},
         cost={"resourceForgedSteel": 30, "resourceWood": 20}),
]

# ---------------------------------------------------------------------------
# Vehicles: variants cloned from every vanilla vehicle (needs --game).
# scale: property-name substring (lowercase) -> multiplier for numeric values
# ---------------------------------------------------------------------------
VEHICLE_VARIANTS = [
    dict(suffix="Turbo", display="Turbo", tint="ff6400",
         scale={"velocitymax": 1.35, "motortorque": 1.35, "torque": 1.35, "brakingtorque": 1.20},
         item_scale={"degradationmax": 0.85},
         cost={"resourceMechanicalParts": 20, "resourceElectricParts": 10}),
    dict(suffix="Armored", display="Armored", tint="5a6450",
         scale={"velocitymax": 0.90, "mass": 1.40},
         item_scale={"degradationmax": 2.50},
         cost={"resourceForgedSteel": 60, "resourceMechanicalParts": 10}),
]

PRESTIGE_KIT = dict(
    name="ascPrestigeKit",
    base="resourceRepairKit",
    display="Weapon Prestige Kit",
    desc=("Use while a maxed (quality 6, full XP) weapon is in your toolbelt. "
          "Resets it to level 1 with a prestige star, keeping level 6 stats."),
    tint="ffd700",
    cost={"resourceRepairKit": 3, "resourceForgedSteel": 25, "resourceElectricParts": 10, "casinoCoin": 2500},
)
