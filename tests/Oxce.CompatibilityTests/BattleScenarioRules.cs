using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>The rules and the files of the battles a landing starts.</summary>
internal static partial class BattleScenario
{
    // BLANKS has two objects (blank, scorched earth); TESTSET's objects follow it as MAP IDs 2 and 3.
    internal const string Rules = """
        alienDeployments:
          - type: UFO_SCOUT
            width: 20
            length: 20
            height: 2
            turnLimit: 15
            chronoTrigger: 2
            cheatTurn: 12
            shade: 9
            terrains: [TEST_TERRAIN]
            race: RACE_TEST
            data:
              - {alienRank: 2, lowQty: 1, highQty: 3, dQty: 1, percentageOutsideUfo: 50, itemSets: [[ITEM_A], [ITEM_B, ITEM_C]]}
              - {customUnitType: VEHICLE, lowQty: 1, itemSets: [[]]}
          - type: UFO_ALIENS
            width: 20
            length: 20
            height: 2
            terrains: [TEST_TERRAIN]
            script: BASIC
            race: RACE_TEST
            data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP], [GRENADE]]}]
          - type: UFO_CIVILIANS
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            race: RACE_TEST
            civilianSpawnNodeRank: 4
            markCiviliansAsVIP: true
            civiliansByType: {CIVILIAN: 2}
            data: [{alienRank: 5, lowQty: 1, highQty: 1, itemSets: [[]]}]
          - type: UFO_POWER
            width: 20
            length: 20
            height: 2
            terrains: [TEST_TERRAIN]
            script: POWER
            objectiveType: 2
            objectivesRequired: 1
            vipSurvivalPercentage: 60
            escapeType: 2
            bughuntMinTurn: 7
            noWeaponPile: true
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_JUNK
            width: 20
            length: 20
            height: 2
            terrains: [TEST_TERRAIN]
            script: JUNK
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_ARMORY
            width: 20
            length: 20
            height: 2
            terrains: [TEST_TERRAIN]
            script: ARMORY
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_RESIZED
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: RESIZED
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_ROADS
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: ROADS
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_CRAFTED
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_TUNNEL
            width: 20
            length: 10
            height: 2
            terrains: [TEST_TERRAIN]
            script: TUNNEL
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_LEVELS
            width: 20
            length: 10
            height: 3
            terrains: [TEST_TERRAIN]
            script: LEVELS
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_SUITED
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            enviroEffects: ENV_SUIT
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_FLOAT
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            enviroEffects: ENV_FLOAT
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_FLOAT_DEEP
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            enviroEffects: ENV_FLOAT
            depth: [1, 1]
            race: RACE_TEST
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_GEAR
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            startingCondition: SC_GEAR
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_REPLACED
            width: 30
            length: 30
            height: 2
            terrains: [TEST_TERRAIN]
            script: CRAFTED
            startingCondition: SC_REPLACE
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_OVERRUN
            width: 20
            length: 20
            height: 6
            terrains: [TEST_TERRAIN]
            script: OVERRUN
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_OVERRUN_SOUTH
            width: 20
            length: 20
            height: 6
            terrains: [TEST_TERRAIN]
            script: OVERRUN_SOUTH
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
          - type: UFO_UNFILLED
            width: 20
            length: 20
            height: 2
            terrains: [TEST_TERRAIN]
            script: UNFILLED
            data: [{customUnitType: ALIEN, lowQty: 1, itemSets: [[]]}]
        terrains:
          - name: TEST_TERRAIN
            mapDataSets: [BLANKS, TESTSET]
            mapBlocks:
              - {name: BIG, width: 20, length: 10, groups: [0]}
              - {name: SMALL, width: 10, length: 10, groups: [0, 1]}
              - {name: ROAD_EW, width: 10, length: 10, groups: [2]}
              - {name: ROAD_NS, width: 10, length: 10, groups: [3]}
              - {name: CROSSING, width: 10, length: 10, groups: [4]}
              - {name: ROOF, width: 10, length: 10, height: 1, groups: [6]}
              - {name: POWER, width: 10, length: 10, groups: [8]}
              - {name: JUNK, width: 10, length: 10, groups: [9], items: {GRENADE: [[1, 1, 0]]}, fuseTimers: {GRENADE: [-2, -2]}}
              - name: ARMORY
                width: 10
                length: 10
                groups: [7]
                items: {GRENADE: [[1, 1, 0], [2, 1, 0]]}
                fuseTimers: {GRENADE: [3, 3]}
                randomizedItems: [{position: [3, 3, 0], amount: 2, itemList: [CLIP]}]
                extendedItems: [{type: GUN, pos: [[4, 4, 0]], ammoDef: [[CLIP, 5]]}]
              - {name: TALL, width: 10, length: 20, groups: [11]}
            script: BASIC
        alienItemLevels: [[0, 0, 0, 0, 0, 0, 0, 0, 0, 0]]
        alienFuel: [CLIP, 50]
        statGrowthMultipliers: {tu: 10}
        statGrowthMultipliersAbs: [{}, {}, {tu: 5}]
        aimMultipliers: [1, 1, 0.5]
        alienRaces:
          - id: RACE_TEST
            members: [ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN]
          - id: RACE_TEST_UNDERWATER
            members: [ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN, ALIEN]
        invs:
          - id: STR_GROUND
            type: 2
          - id: STR_RIGHT_HAND
            type: 1
          - id: STR_LEFT_HAND
            type: 1
          - id: STR_BELT
            slots: [[0, 0], [1, 0]]
            costs: {STR_RIGHT_HAND: 4, STR_LEFT_HAND: 4}
          - id: STR_BACK_PACK
            slots: [[0, 0]]
            costs: {STR_RIGHT_HAND: 8, STR_LEFT_HAND: 2}
        enviroEffects:
          - type: ENV_SUIT
            armorTransformations: {ARMOR: SUIT}
          - type: ENV_FLOAT
            armorTransformations: {ARMOR: FLOAT_SUIT}
        startingConditions:
          - type: SC_GEAR
            forbiddenVehicles: [VEHICLE_B]
            forbiddenItems: [GRENADE, VEHICLE_AMMO]
          - type: SC_REPLACE
            forbiddenArmors: [ARMOR]
            defaultArmor: {RECRUIT: {SUIT: 2}}
        armors:
          - type: SUIT
            movementType: 1
            builtInWeapons: [GUN, CLIP, GRENADE]
            specialWeapon: AMP
            storeItem: SUPPLY
            corpseBattle: [CORPSE]
            corpseGeo: CORPSE
            loftempsSet: [0]
          - type: FLOAT_SUIT
            movementType: 3
            corpseBattle: [CORPSE]
            corpseGeo: CORPSE
            loftempsSet: [0]
          - type: VEHICLE_ARMOR
            size: 2
            allowInv: false
            specialWeapon: RAM
            stats: {tu: 10}
            corpseBattle: [CORPSE, CORPSE, CORPSE, CORPSE]
            corpseGeo: CORPSE
            loftempsSet: [0, 0, 0, 0]
          - type: SMALL_VEHICLE_ARMOR
            size: 1
            allowInv: false
            corpseBattle: [CORPSE]
            corpseGeo: CORPSE
            loftempsSet: [0]
        items:
          - type: VEHICLE
            fixedWeapon: true
            battleType: 1
            compatibleAmmo: [VEHICLE_AMMO]
            turretType: 2
          - type: VEHICLE_AMMO
            battleType: 2
            clipSize: 30
          - type: RAM
            battleType: 3
            clipSize: -1
          - type: GUN
            battleType: 1
            compatibleAmmo: [CLIP]
            weight: 1
          - type: CLIP
            battleType: 2
            clipSize: 12
            weight: 1
          - type: GRENADE
            battleType: 4
            weight: 1
          - type: AMP
            battleType: 9
          - type: VEHICLE_B
            fixedWeapon: true
        units:
          - type: CIVILIAN
            armor: SMALL_VEHICLE_ARMOR
          - type: ALIEN
            armor: SMALL_VEHICLE_ARMOR
            stats: {tu: 50, firing: 61}
          - type: VEHICLE
            armor: VEHICLE_ARMOR
            stats: {tu: 60, health: 50}
          - type: VEHICLE_B
            armor: SMALL_VEHICLE_ARMOR
        crafts:
          - type: SHIP
            battlescapeTerrainData:
              name: SHIP_MAP
              mapDataSets: [BLANKS, SHIPSET]
              mapBlocks: [{name: SHIPBLOCK, width: 10, length: 10}]
        ufos:
          - type: UFO_SCOUT
            battlescapeTerrainData:
              name: SCOUT_MAP
              mapDataSets: [BLANKS, UFOSET]
              mapBlocks: [{name: SCOUTBLOCK, width: 10, length: 20, groups: [0, 5]}]
        mapScripts:
          - type: POWER
            commands:
              - {type: addBlock, groups: [8], rects: [[0, 0, 1, 1]]}
              - {type: fillArea}
          - type: JUNK
            commands:
              - {type: addBlock, groups: [9], rects: [[0, 0, 1, 1]]}
              - {type: fillArea}
          - type: ARMORY
            commands:
              - {type: addBlock, groups: [7], rects: [[0, 0, 1, 1]]}
              - {type: fillArea}
          - type: BASIC
            commands:
              - {type: addBlock, size: [2, 1], rects: [[0, 0, 2, 1]]}
              - {type: fillArea}
          - type: RESIZED
            commands:
              - {type: resize, size: [2, 2, 2], label: 1}
              - {type: addBlock, size: [2, 1], rects: [[0, 1, 2, 1]], label: 2}
              - {type: checkBlock, groups: [0], rects: [[0, 0, 2, 1]], label: 3}
              - {type: removeBlock, rects: [[0, 1, 1, 1]], conditionals: [-3], label: 4}
              - {type: fillArea, conditionals: [4]}
          - type: ROADS
            commands:
              - {type: addLine, direction: both}
              - {type: fillArea}
          - type: CRAFTED
            commands:
              - {type: addCraft}
              - {type: addUFO}
              - {type: fillArea}
          - type: TUNNEL
            commands:
              - {type: fillArea}
              - type: digTunnel
                direction: horizontal
                rects: [[3, 3, 3, 4]]
                tunnelData:
                  level: 0
                  MCDReplacements:
                    - {type: floor, set: 1, entry: 1}
                    - {type: northWall, set: 1, entry: 0}
                    - {type: corner, set: 1, entry: 0}
          - type: LEVELS
            commands:
              - type: fillArea
                verticalLevels:
                  - {type: ground, groups: [0]}
                  - {type: middle, groups: [0]}
                  - {type: ceiling, blocks: [5]}
          - type: OVERRUN
            commands:
              - type: addBlock
                size: [1, 1]
                rects: [[1, 0, 1, 1]]
                verticalLevels:
                  - {type: ground, blocks: [1]}
                  - {type: ceiling, blocks: [0]}
              - {type: fillArea}
          - type: OVERRUN_SOUTH
            commands:
              - type: addBlock
                size: [1, 1]
                rects: [[0, 1, 1, 1]]
                verticalLevels:
                  - {type: ground, blocks: [1]}
                  - {type: ceiling, blocks: [9]}
              - {type: fillArea}
          - type: UNFILLED
            commands:
              - {type: addBlock, groups: [1]}
        """;

    /// <summary>A one-level MAP with MAP ID 4 (the power source) as the object part of the given tiles.</summary>
    private static byte[] WithObjects(byte[] map, params int[] tiles)
    {
        foreach (var tile in tiles) map[3 + tile * 4 + 3] = 4;
        return map;
    }

    internal static Files TerrainFiles(Action<Dictionary<string, byte[]>>? adjust = null)
    {
        var files = TerrainFileMap();
        adjust?.Invoke(files);
        return new(files);
    }

    private static Dictionary<string, byte[]> TerrainFileMap() => new()
    {
        ["GEODATA/LOFTEMPS.DAT"] = Loftemps(),
        ["TERRAIN/BLANKS.MCD"] = Mcd(Record(), Record((42, 1))),
        // TESTSET's third object (MAP ID 4) is a UFO power source (special type 2).
        ["TERRAIN/TESTSET.MCD"] = Mcd(Record((42, 2)), Record((42, 3)), Record((42, 4), (59, 2))),
        // BIG has a floor on its top level only; SMALL has one level of TESTSET's first object.
        ["MAPS/BIG.MAP"] = Map(10, 20, 3, 0),
        ["ROUTES/BIG.RMP"] = [],
        ["MAPS/SMALL.MAP"] = Map(10, 10, 2),
        // A node on the east edge (an alien spawn node, rank 4) linking east (253), west (251) and to the second node, which lies outside the
        // block (x 12) and is culled; then an X-COM spawn node (rank 1, priority 1).
        ["ROUTES/SMALL.RMP"] = [.. RouteNode(9, 5, 0, [253, 251, 1], rank: 4, priority: 1), .. RouteNode(12, 5, 0, []),
            .. RouteNode(2, 2, 0, [], rank: 1, priority: 1)],
        ["MAPS/ROAD_EW.MAP"] = Map(10, 10, 2),
        ["ROUTES/ROAD_EW.RMP"] = [],
        ["MAPS/ROAD_NS.MAP"] = Map(10, 10, 2),
        ["ROUTES/ROAD_NS.RMP"] = [],
        ["MAPS/CROSSING.MAP"] = Map(10, 10, 3),
        ["MAPS/ROOF.MAP"] = Map(10, 10, 3),
        ["ROUTES/ROOF.RMP"] = [],
        // The craft's floor is a start point (special type 1).
        ["TERRAIN/SHIPSET.MCD"] = Mcd(Record((42, 7), (59, 1))),
        // The craft's skin 2: the same start point floor with armor 9.
        ["TERRAIN/SHIPSET_2.MCD"] = Mcd(Record((42, 9), (59, 1))),
        ["TERRAIN/UFOSET.MCD"] = Mcd(Record((42, 8))),
        ["MAPS/SHIPBLOCK.MAP"] = Map(10, 10, 2),
        ["ROUTES/SHIPBLOCK.RMP"] = RouteNode(4, 4, 0, []),
        ["MAPS/SCOUTBLOCK.MAP"] = Map(20, 10, 2),
        ["ROUTES/SCOUTBLOCK.RMP"] = [],
        ["ROUTES/CROSSING.RMP"] = [],
        ["MAPS/ARMORY.MAP"] = Map(10, 10, 2),
        ["MAPS/POWER.MAP"] = WithObjects(Map(10, 10, 2), 55, 56),
        ["ROUTES/POWER.RMP"] = RouteNode(8, 8, 0, [], rank: 4, priority: 1),
        ["MAPS/JUNK.MAP"] = Map(10, 10, 2),
        ["ROUTES/JUNK.RMP"] = RouteNode(8, 8, 0, [], rank: 4, priority: 1),
        ["ROUTES/ARMORY.RMP"] = RouteNode(8, 8, 0, [], rank: 4, priority: 1),
        ["MAPS/TALL.MAP"] = Map(20, 10, 2),
        ["ROUTES/TALL.RMP"] = [],
    };
}
