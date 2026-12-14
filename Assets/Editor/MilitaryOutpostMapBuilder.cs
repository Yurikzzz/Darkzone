using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Builds the Stage 4 Military Outpost Darkzone arena inside Zone_04 using
/// MapGrid_Template (0.5 cellSize), Assets/Tiles tilesets, Military_PerimeterWall horizontal borders,
/// iron fence vertical borders, and Military/Residential prop prefabs.
/// </summary>
public static class MilitaryOutpostMapBuilder
{
    private const string MapTemplatePath = "Assets/Tiles/MapGrid_Template.prefab";
    private const string TilesRoot = "Assets/Tiles";
    private const string PrefabsRoot = "Assets/Prefabs";
    private const string Zone04AssetPath = "Assets/Zones/Zone_04.asset";
    private const string CratePrefabPath = "Assets/Prefabs/Crate.prefab";
    private const string EnemySpawnPrefabPath = "Assets/Prefabs/EnemySpawn.prefab";
    private const string CommonEnemyPrefabPath = "Assets/Prefabs/CommonEnemy.prefab";
    private const string CrateSpritePath = "Assets/ModernExteriors/ME_Theme_Sorter_32x32/23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Military_Tent_Box_Closed.png";

    // Playable perimeter in local 0.5-unit grid cells around Zone_04 at (360, 0, 0)
    // 30 x 20 world units (X = 345.0..374.5, Y = -10.0..+9.5)
    private const int FenceXMin = -30;
    private const int FenceXMax = 29;
    private const int FenceYMin = -20;
    private const int FenceYMax = 19;

    // Off-screen left road extension (X = 327.0, 18 world units west of West blockade)
    private const int RoadExtXMin = -66;

    [MenuItem("Tools/Darkzone/Build Military Outpost Map")]
    public static void BuildMap()
    {
        GameObject zone4 = FindZone04Root();
        if (zone4 == null)
        {
            Debug.LogError("[MilitaryOutpostMapBuilder] Could not find 'Zone_04' root GameObject in the active scene.");
            return;
        }

        GameObject templatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapTemplatePath);
        if (templatePrefab == null)
        {
            Debug.LogError($"[MilitaryOutpostMapBuilder] Missing map grid template at '{MapTemplatePath}'.");
            return;
        }

        ZoneSectorRoot sectorRoot = zone4.GetComponent<ZoneSectorRoot>() ?? zone4.AddComponent<ZoneSectorRoot>();
        ZoneData zone04 = AssetDatabase.LoadAssetAtPath<ZoneData>(Zone04AssetPath);
        if (zone04 != null)
            sectorRoot.ZoneData = zone04;

        // Remove previous generated Map for idempotency
        Transform existingMap = zone4.transform.Find("Map");
        if (existingMap != null)
            Object.DestroyImmediate(existingMap.gameObject);

        // Instantiate 0.5x0.5 MapGrid_Template at Zone_04 local origin (world 360, 0, 0)
        GameObject mapRoot = (GameObject)PrefabUtility.InstantiatePrefab(templatePrefab, zone4.transform);
        mapRoot.name = "Map";
        mapRoot.transform.localPosition = Vector3.zero;
        mapRoot.transform.localRotation = Quaternion.identity;
        mapRoot.transform.localScale = Vector3.one;

        Tilemap groundTilemap = GetRequiredTilemap(mapRoot.transform, "GroundTilemap");
        Tilemap pavementTilemap = GetRequiredTilemap(mapRoot.transform, "PavementTilemap");
        Tilemap detailTilemap = GetRequiredTilemap(mapRoot.transform, "DetailTilemap");
        Tilemap borderTilemap = GetRequiredTilemap(mapRoot.transform, "BorderTilemap");

        Transform wallsRoot = CreateChildGroup(mapRoot.transform, "PerimeterWalls");
        Transform propsRoot = CreateChildGroup(mapRoot.transform, "Props");
        Transform collidersRoot = CreateChildGroup(mapRoot.transform, "PerimeterColliders");

        PaintGround(groundTilemap);
        PaintPavements(pavementTilemap);
        PaintDetails(detailTilemap);
        PaintBordersAndColliders(borderTilemap, wallsRoot, collidersRoot);
        PlaceMilitaryProps(propsRoot);
        UpdateGameplayObjects(zone4.transform);

        Physics2D.SyncTransforms();
        EditorUtility.SetDirty(zone4);
        EditorSceneManager.MarkSceneDirty(zone4.scene);
        Debug.Log("[MilitaryOutpostMapBuilder] Successfully built 'Military Outpost' arena inside Zone_04.");
    }

    private static GameObject FindZone04Root()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        foreach (GameObject root in activeScene.GetRootGameObjects())
        {
            if (root.name == "Zone_04")
                return root;
        }
        return GameObject.Find("Zone_04");
    }

    private static Tilemap GetRequiredTilemap(Transform mapRoot, string childName)
    {
        Transform child = mapRoot.Find(childName);
        Tilemap tm = child != null ? child.GetComponent<Tilemap>() : null;
        if (tm == null)
            Debug.LogError($"[MilitaryOutpostMapBuilder] Missing Tilemap '{childName}' in MapGrid_Template.");
        return tm;
    }

    private static Transform CreateChildGroup(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        return go.transform;
    }

    private static Tile LoadTile(string subfolder, string tileName)
    {
        string path = $"{TilesRoot}/{subfolder}/{tileName}.asset";
        Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
        if (tile == null)
            Debug.LogError($"[MilitaryOutpostMapBuilder] Missing tile asset at '{path}'.");
        return tile;
    }

    private static Sprite LoadBestSprite(string fullAssetPath)
    {
        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fullAssetPath);
        Sprite best = null;
        float bestArea = -1f;
        if (subAssets != null)
        {
            foreach (Object obj in subAssets)
            {
                if (obj is Sprite sp)
                {
                    float area = sp.rect.width * sp.rect.height;
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = sp;
                    }
                }
            }
        }
        return best != null ? best : AssetDatabase.LoadAssetAtPath<Sprite>(fullAssetPath);
    }

    private static GameObject SpawnProp(Transform parent, string folder, string prefabName, string instanceName, Vector2 worldPos)
    {
        string path = $"{PrefabsRoot}/{folder}/{prefabName}.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError($"[MilitaryOutpostMapBuilder] Missing prefab at '{path}'.");
            return null;
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.name = instanceName;
        instance.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
        return instance;
    }

    private static int CellHash(int gx, int gy, int mod)
    {
        return Mathf.Abs((gx * 73856093) ^ (gy * 19349663)) % mod;
    }

    // ── Tilemap Painting ─────────────────────────────────────────────────

    private static void PaintGround(Tilemap groundTm)
    {
        Tile grassFill = LoadTile("Grass", "Grass_Fill");
        Tile gravel = LoadTile("Grounds", "Ground_Gravel");
        Tile dirtSandy = LoadTile("Grounds", "Ground_Dirt_Sandy");
        Tile asphaltClean = LoadTile("Grounds", "Ground_Asphalt_Clean");
        Tile[] asphaltVars = new Tile[8];
        for (int i = 0; i < 8; i++)
            asphaltVars[i] = LoadTile("Grounds", $"Ground_Asphalt_Var{i + 1}");

        // Fill base grass across full outpost & West off-screen extension
        for (int gx = RoadExtXMin; gx <= 37; gx++)
        {
            for (int gy = -22; gy <= 21; gy++)
                groundTm.SetTile(new Vector3Int(gx, gy, 0), grassFill);
        }

        // Gravel road shoulders along the off-screen West access road
        for (int gx = RoadExtXMin; gx <= -28; gx++)
        {
            groundTm.SetTile(new Vector3Int(gx, -9, 0), gravel);
            groundTm.SetTile(new Vector3Int(gx, 0, 0), gravel);
        }

        // West access road + central compound asphalt
        PaintAsphaltRect(groundTm, RoadExtXMin, -8, 10, -1, asphaltClean, asphaltVars);
        PaintAsphaltRect(groundTm, -27, -8, 12, 4, asphaltClean, asphaltVars);

        // NW Command yard gravel
        for (int gx = -28; gx <= -2; gx++)
        {
            for (int gy = 5; gy <= 17; gy++)
                groundTm.SetTile(new Vector3Int(gx, gy, 0), gravel);
        }

        // SW Firing Range & Supply Yard (gravel border + sandy dirt interior)
        for (int gx = -28; gx <= 6; gx++)
        {
            for (int gy = -18; gy <= -9; gy++)
            {
                bool isInterior = gx >= -27 && gx <= 5 && gy >= -17 && gy <= -10;
                groundTm.SetTile(new Vector3Int(gx, gy, 0), isInterior ? dirtSandy : gravel);
            }
        }
    }

    private static void PaintAsphaltRect(Tilemap tm, int gxMin, int gyMin, int gxMax, int gyMax, Tile clean, Tile[] vars)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                int h = CellHash(gx, gy, 12);
                Tile chosen = h < 4 ? clean : vars[h - 4];
                tm.SetTile(new Vector3Int(gx, gy, 0), chosen);
            }
        }
    }

    private static void PaintPavements(Tilemap pavementTm)
    {
        Tile darkFill = LoadTile("Pavements", "Pavement_Dark_Fill");
        Tile slateFill = LoadTile("Pavements", "Pavement_Slate_Fill");

        // NE Hangar & Air Staging apron
        for (int gx = 0; gx <= 27; gx++)
        {
            for (int gy = 3; gy <= 17; gy++)
                pavementTm.SetTile(new Vector3Int(gx, gy, 0), darkFill);
        }

        // SE Extraction Helipad apron
        for (int gx = 10; gx <= 27; gx++)
        {
            for (int gy = -17; gy <= -2; gy++)
                pavementTm.SetTile(new Vector3Int(gx, gy, 0), darkFill);
        }

        // Command Tent walkway
        for (int gx = -16; gx <= -11; gx++)
        {
            for (int gy = 5; gy <= 8; gy++)
                pavementTm.SetTile(new Vector3Int(gx, gy, 0), slateFill);
        }
    }

    private static void PaintDetails(Tilemap detailTm)
    {
        Tile dashH = LoadTile("Grounds", "Ground_RoadLine_Dash_H");
        Tile crossH = LoadTile("Pavements", "Pavement_Crosswalk_H_Mid");

        // West road center dashes extending off-screen to the left
        for (int gx = RoadExtXMin + 2; gx <= -28; gx += 3)
            detailTm.SetTile(new Vector3Int(gx, -5, 0), dashH);

        // Checkpoint stop stripes just inside the West blockade
        int[] stopYs = { -8, -6, -4, -2 };
        foreach (int gy in stopYs)
            detailTm.SetTile(new Vector3Int(-26, gy, 0), crossH);

        // Off-screen grass scatter details
        Tile[] details = {
            LoadTile("Grass", "Grass_Detail_Tuft_1"),
            LoadTile("Grass", "Grass_Detail_Tuft_2"),
            LoadTile("Grass", "Grass_Detail_Tuft_3"),
            LoadTile("Grass", "Grass_Detail_Tuft_4"),
            LoadTile("Grass", "Grass_Detail_DirtSpot_S"),
            LoadTile("Grass", "Grass_Detail_DirtSpot_L"),
        };

        ScatterGrassDetails(detailTm, RoadExtXMin + 1, 2, -31, 18, details);
        ScatterGrassDetails(detailTm, RoadExtXMin + 1, -19, -31, -11, details);
    }

    private static void ScatterGrassDetails(Tilemap detailTm, int gxMin, int gyMin, int gxMax, int gyMax, Tile[] details)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                if (CellHash(gx, gy, 11) == 0)
                {
                    Tile t = details[CellHash(gx + 17, gy + 31, details.Length)];
                    detailTm.SetTile(new Vector3Int(gx, gy, 0), t);
                }
            }
        }
    }

    private static void PaintBordersAndColliders(Tilemap borderTm, Transform wallsRoot, Transform collidersRoot)
    {
        // 1. Horizontal Borders (North & South): Military_PerimeterWall.prefab
        int index = 0;
        for (float x = 345.35f; x <= 374.75f; x += 0.89f)
        {
            index++;
            GameObject northWall = SpawnProp(wallsRoot, "Military", "Military_PerimeterWall", $"PerimeterWall_North_{index}", new Vector2(x, 9.9f));
            if (northWall != null)
            {
                SpriteRenderer sr = northWall.GetComponent<SpriteRenderer>();
                if (sr != null) sr.sortingOrder = -1;
            }

            GameObject southWall = SpawnProp(wallsRoot, "Military", "Military_PerimeterWall", $"PerimeterWall_South_{index}", new Vector2(x, -9.1f));
            if (southWall != null)
            {
                SpriteRenderer sr = southWall.GetComponent<SpriteRenderer>();
                if (sr != null) sr.sortingOrder = 5;
            }
        }

        // 2. Vertical Borders (West & East): Regular Iron Fence
        Tile fenceW = LoadTile("Borders", "Border_IronFence_W");
        Tile fenceE = LoadTile("Borders", "Border_IronFence_E");
        Tile fenceWPost = LoadTile("Borders", "Border_IronFence_W_Post");
        Tile fenceEPost = LoadTile("Borders", "Border_IronFence_E_Post");

        // East vertical iron fence (continuous)
        borderTm.SetTile(new Vector3Int(FenceXMax, -19, 0), fenceEPost);
        borderTm.SetTile(new Vector3Int(FenceXMax, 18, 0), fenceEPost);
        for (int gy = -18; gy <= 17; gy++)
            borderTm.SetTile(new Vector3Int(FenceXMax, gy, 0), fenceE);

        // West vertical iron fence with clean opening for the West access road (gy = -8..-1)
        borderTm.SetTile(new Vector3Int(FenceXMin, 0, 0), fenceWPost);
        borderTm.SetTile(new Vector3Int(FenceXMin, 18, 0), fenceWPost);
        for (int gy = 1; gy <= 17; gy++)
            borderTm.SetTile(new Vector3Int(FenceXMin, gy, 0), fenceW);

        borderTm.SetTile(new Vector3Int(FenceXMin, -19, 0), fenceWPost);
        borderTm.SetTile(new Vector3Int(FenceXMin, -9, 0), fenceWPost);
        for (int gy = -18; gy <= -10; gy++)
            borderTm.SetTile(new Vector3Int(FenceXMin, gy, 0), fenceW);

        TilemapCollider2D tmc = borderTm.GetComponent<TilemapCollider2D>();
        if (tmc != null) tmc.ProcessTilemapChanges();
        CompositeCollider2D cc = borderTm.GetComponent<CompositeCollider2D>();
        if (cc != null) cc.GenerateGeometry();

        // 3. Leak-proof continuous perimeter & blockade colliders
        CreatePerimeterColliderBox(collidersRoot, "WallCollider_North", new Vector2(360.0f, 9.15f), new Vector2(30.5f, 0.70f));
        CreatePerimeterColliderBox(collidersRoot, "WallCollider_South", new Vector2(360.0f, -9.85f), new Vector2(30.5f, 0.70f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_East", new Vector2(374.80f, -0.25f), new Vector2(0.45f, 19.6f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_WestNorth", new Vector2(345.20f, 4.75f), new Vector2(0.45f, 9.6f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_WestSouth", new Vector2(345.20f, -7.25f), new Vector2(0.45f, 5.4f));
        CreatePerimeterColliderBox(collidersRoot, "RoadblockCollider_West", new Vector2(345.50f, -2.0f), new Vector2(2.0f, 4.6f));
    }

    private static void CreatePerimeterColliderBox(Transform parent, string name, Vector2 worldCenter, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(worldCenter.x, worldCenter.y, 0f);
        BoxCollider2D col = go.AddComponent<BoxCollider2D>();
        col.isTrigger = false;
        col.size = size;
    }

    // ── Military Prop Placement ──────────────────────────────────────────

    private static void PlaceMilitaryProps(Transform propsRoot)
    {
        // 1. West Checkpoint Roadblock (sealing the left road opening)
        SpawnProp(propsRoot, "Military", "Military_Tank", "Checkpoint_Tank", new Vector2(345.8f, -1.2f));
        SpawnProp(propsRoot, "Military", "Military_Barrier", "Checkpoint_Barrier", new Vector2(346.0f, -3.4f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Checkpoint_Sandbags_N", new Vector2(348.0f, -2.2f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Checkpoint_Sandbags_S", new Vector2(348.0f, -3.5f));
        SpawnProp(propsRoot, "Military", "Military_BarbedWire", "Checkpoint_BarbedWire_N", new Vector2(345.5f, 0.1f));
        SpawnProp(propsRoot, "Military", "Military_BarbedWire", "Checkpoint_BarbedWire_S", new Vector2(345.5f, -4.3f));
        SpawnProp(propsRoot, "Military", "Military_WarningSign", "Checkpoint_Warning_N", new Vector2(347.4f, -0.2f));
        SpawnProp(propsRoot, "Military", "Military_WarningSign", "Checkpoint_Warning_S", new Vector2(347.6f, -4.3f));
        SpawnProp(propsRoot, "Military", "Military_TirePile", "Checkpoint_TirePile", new Vector2(346.5f, -4.4f));

        // 2. Off-Screen Left Road Scenery (X = 330..343)
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "OffscreenRoad_CarWreck_1", new Vector2(341.0f, -2.8f));
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "OffscreenRoad_CarWreck_2", new Vector2(334.2f, -1.4f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "OffscreenRoad_Sandbags_1", new Vector2(342.5f, -1.2f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "OffscreenRoad_Sandbags_2", new Vector2(338.0f, -3.4f));
        SpawnProp(propsRoot, "Military", "Military_BarbedWire", "OffscreenRoad_BarbedWire_1", new Vector2(342.8f, -3.8f));
        SpawnProp(propsRoot, "Military", "Military_BarbedWire", "OffscreenRoad_BarbedWire_2", new Vector2(336.5f, -0.4f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "OffscreenRoad_LightPole_1", new Vector2(340.5f, 0.6f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "OffscreenRoad_LightPole_2", new Vector2(333.5f, -4.4f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenRoad_Tree_1", new Vector2(341.5f, 4.2f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenRoad_Tree_2", new Vector2(335.5f, 3.0f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenRoad_Tree_3", new Vector2(339.5f, -6.5f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenRoad_Tree_4", new Vector2(332.0f, -6.2f));

        // 3. NW — Command & Comms
        SpawnProp(propsRoot, "Military", "Military_WatchTower", "WatchTower_NW", new Vector2(346.6f, 6.2f));
        SpawnProp(propsRoot, "Military", "Military_RadioTower", "RadioTower_NW", new Vector2(349.0f, 6.4f));
        SpawnProp(propsRoot, "Military", "Military_Tent", "CommandTent_NW", new Vector2(353.2f, 6.4f));
        SpawnProp(propsRoot, "Military", "Military_CommandTable", "CommandTable_NW", new Vector2(356.8f, 7.2f));
        SpawnProp(propsRoot, "Military", "Military_TacticalBoard", "TacticalBoard_NW", new Vector2(358.2f, 7.3f));
        SpawnProp(propsRoot, "Military", "Military_Locker", "Locker_NW", new Vector2(356.6f, 5.2f));
        SpawnProp(propsRoot, "Military", "Military_SupplyShelf", "SupplyShelf_NW", new Vector2(358.2f, 5.2f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "LightPole_NW", new Vector2(350.5f, 2.8f));
        SpawnProp(propsRoot, "Military", "Military_Crate", "MilitaryCrate_NW", new Vector2(348.2f, 2.2f));

        // 4. NE — Hangar & Air Staging
        SpawnProp(propsRoot, "Military", "Military_Hangar", "Hangar_NE", new Vector2(363.2f, 6.5f));
        SpawnProp(propsRoot, "Military", "Military_Helicopter", "Helicopter_NE", new Vector2(370.4f, 6.4f));
        SpawnProp(propsRoot, "Military", "Military_Container", "Container_NE_West", new Vector2(362.0f, 2.8f));
        SpawnProp(propsRoot, "Military", "Military_Container", "Container_NE_East", new Vector2(372.4f, 2.5f));
        SpawnProp(propsRoot, "Military", "Military_TirePile", "TirePile_NE", new Vector2(365.5f, 3.0f));
        SpawnProp(propsRoot, "Military", "Military_Crate", "MilitaryCrate_NE", new Vector2(366.8f, 7.5f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "LightPole_NE", new Vector2(367.2f, 3.5f));

        // 5. SW — Firing Range & Supply Yard
        SpawnProp(propsRoot, "Military", "Military_Container", "Container_SW", new Vector2(347.8f, -6.8f));
        SpawnProp(propsRoot, "Military", "Military_BunkBed", "BunkBed_SW", new Vector2(350.4f, -7.2f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Range_Sandbags_1", new Vector2(354.5f, -5.6f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Range_Sandbags_2", new Vector2(356.0f, -5.6f));
        SpawnProp(propsRoot, "Military", "Military_Target", "Range_Target_1", new Vector2(354.5f, -7.2f));
        SpawnProp(propsRoot, "Military", "Military_Target", "Range_Target_2", new Vector2(356.0f, -7.2f));
        SpawnProp(propsRoot, "Military", "Military_Target", "Range_Target_3", new Vector2(357.5f, -7.2f));
        SpawnProp(propsRoot, "Military", "Military_Crate", "MilitaryCrate_SW", new Vector2(359.5f, -7.1f));
        SpawnProp(propsRoot, "Military", "Military_TirePile", "TirePile_SW", new Vector2(361.6f, -7.1f));
        SpawnProp(propsRoot, "Military", "Military_BarbedWire", "BarbedWire_SW_1", new Vector2(352.2f, -7.6f));
        SpawnProp(propsRoot, "Military", "Military_BarbedWire", "BarbedWire_SW_2", new Vector2(362.8f, -5.0f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "LightPole_SW", new Vector2(352.5f, -5.2f));

        // 6. SE — Extraction Helipad
        SpawnProp(propsRoot, "Residential", "Residential_Helipad", "Outpost_EvacHelipad", new Vector2(369.5f, -4.8f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "LightPole_Evac_NW", new Vector2(365.0f, -1.4f));
        SpawnProp(propsRoot, "Military", "Military_LightPole", "LightPole_Evac_NE", new Vector2(373.8f, -1.4f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Sandbags_Evac_SW", new Vector2(365.0f, -7.4f));
        SpawnProp(propsRoot, "Military", "Military_WarningSign", "WarningSign_Evac", new Vector2(365.2f, -3.5f));

        // 7. Central Compound Tactical Cover
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Central_Sandbags_N", new Vector2(356.5f, -1.2f));
        SpawnProp(propsRoot, "Military", "Military_Sandbags", "Central_Sandbags_E", new Vector2(362.2f, -2.5f));
        SpawnProp(propsRoot, "Military", "Military_Crate", "Central_MilitaryCrate", new Vector2(359.2f, 0.2f));
    }

    // ── Gameplay Objects Wiring & Placement ──────────────────────────────

    private static void UpdateGameplayObjects(Transform zone4Transform)
    {
        // SpawnPoint on the West-Central access road inside the outpost
        Transform spawnPoint = zone4Transform.Find("SpawnPoint");
        if (spawnPoint != null)
            spawnPoint.position = new Vector3(351.5f, -2.0f, 0f);
        else
            Debug.LogWarning("[MilitaryOutpostMapBuilder] Could not find 'Zone_04/SpawnPoint'.");

        // ExitTeleporter centered on the SE Helipad
        Transform exitTeleporter = zone4Transform.Find("ExitTeleporter");
        if (exitTeleporter != null)
        {
            exitTeleporter.position = new Vector3(369.5f, -4.8f, 0f);
            BoxCollider2D col = exitTeleporter.GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                col.offset = Vector2.zero;
                col.size = new Vector2(4.8f, 3.8f);
            }

            ZoneTeleporter zt = exitTeleporter.GetComponent<ZoneTeleporter>();
            if (zt != null)
            {
                SerializedObject so = new SerializedObject(zt);
                SerializedProperty destProp = so.FindProperty("destination");
                if (destProp != null && destProp.objectReferenceValue == null)
                {
                    GameObject safeZoneEnter = GameObject.Find("SafeZone/ZoneEnter");
                    if (safeZoneEnter != null)
                        destProp.objectReferenceValue = safeZoneEnter.transform;
                }
                SerializedProperty durProp = so.FindProperty("evacDuration");
                if (durProp != null) durProp.floatValue = 15f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        else
        {
            Debug.LogWarning("[MilitaryOutpostMapBuilder] Could not find 'Zone_04/ExitTeleporter'.");
        }

        // Remove any extra crates so strictly 5 remain
        var toRemove = new List<GameObject>();
        foreach (Transform ch in zone4Transform)
        {
            if (ch.name.StartsWith("Crate")
                && ch.name != "Crate"
                && ch.name != "Crate (1)"
                && ch.name != "Crate (2)"
                && ch.name != "Crate (3)"
                && ch.name != "Crate (4)")
            {
                toRemove.Add(ch.gameObject);
            }
        }
        foreach (GameObject go in toRemove)
            Object.DestroyImmediate(go);

        // Exactly 5 Crates (Waves 5, 15, 25, 35, 45)
        Sprite crateSprite = LoadBestSprite(CrateSpritePath);
        ConfigureCrate(GetOrInstantiateChild(zone4Transform, "Crate", CratePrefabPath), new Vector3(353.2f, 3.6f, 0f), crateSprite, 5);
        ConfigureCrate(GetOrInstantiateChild(zone4Transform, "Crate (1)", CratePrefabPath), new Vector3(350.8f, -5.6f, 0f), crateSprite, 15);
        ConfigureCrate(GetOrInstantiateChild(zone4Transform, "Crate (2)", CratePrefabPath), new Vector3(356.5f, -2.4f, 0f), crateSprite, 25);
        ConfigureCrate(GetOrInstantiateChild(zone4Transform, "Crate (3)", CratePrefabPath), new Vector3(367.2f, 1.8f, 0f), crateSprite, 35);
        ConfigureCrate(GetOrInstantiateChild(zone4Transform, "Crate (4)", CratePrefabPath), new Vector3(363.5f, -6.4f, 0f), crateSprite, 45);

        // 4 EnemySpawners wired with CommonEnemy.prefab
        GameObject commonEnemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CommonEnemyPrefabPath);
        ConfigureSpawner(GetOrInstantiateChild(zone4Transform, "EnemySpawn_WestRoad", EnemySpawnPrefabPath), new Vector3(349.5f, -2.0f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone4Transform, "EnemySpawn_NorthCommand", EnemySpawnPrefabPath), new Vector3(358.2f, 2.4f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone4Transform, "EnemySpawn_SouthRange", EnemySpawnPrefabPath), new Vector3(357.5f, -5.8f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone4Transform, "EnemySpawn_EastApron", EnemySpawnPrefabPath), new Vector3(368.5f, -0.2f, 0f), 12f, commonEnemyPrefab);
    }

    private static GameObject GetOrInstantiateChild(Transform parent, string childName, string prefabPath)
    {
        Transform existing = parent.Find(childName);
        if (existing != null)
            return existing.gameObject;

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[MilitaryOutpostMapBuilder] Prefab not found at '{prefabPath}' for '{childName}'.");
            return null;
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.name = childName;
        return instance;
    }

    private static void ConfigureCrate(GameObject crateObj, Vector3 worldPos, Sprite crateSprite, int requiredWave)
    {
        if (crateObj == null) return;

        crateObj.transform.position = worldPos;
        crateObj.transform.localScale = new Vector3(0.7f, 0.7f, 1f);

        SpriteRenderer sr = crateObj.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            if (crateSprite != null) sr.sprite = crateSprite;
            sr.color = Color.white;
            sr.sortingLayerName = "Default";
            sr.sortingOrder = 2;
        }

        LootChest chest = crateObj.GetComponent<LootChest>();
        if (chest != null)
        {
            SerializedObject so = new SerializedObject(chest);
            SerializedProperty waveProp = so.FindProperty("requiredWave");
            if (waveProp != null)
                waveProp.intValue = Mathf.Max(1, requiredWave);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void ConfigureSpawner(GameObject spawnerObj, Vector3 worldPos, float detectionRange, GameObject enemyPrefab)
    {
        if (spawnerObj == null) return;

        spawnerObj.transform.position = worldPos;
        EnemySpawner spawner = spawnerObj.GetComponent<EnemySpawner>();
        if (spawner != null)
        {
            SerializedObject so = new SerializedObject(spawner);
            SerializedProperty rangeProp = so.FindProperty("detectionRange");
            if (rangeProp != null)
                rangeProp.floatValue = detectionRange;

            if (enemyPrefab != null)
            {
                SerializedProperty poolProp = so.FindProperty("enemyPool");
                if (poolProp != null)
                {
                    poolProp.arraySize = 1;
                    SerializedProperty el = poolProp.GetArrayElementAtIndex(0);
                    el.FindPropertyRelative("prefab").objectReferenceValue = enemyPrefab;
                    el.FindPropertyRelative("weight").floatValue = 70f;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
