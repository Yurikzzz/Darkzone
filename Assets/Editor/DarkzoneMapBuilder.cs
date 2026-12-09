using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class DarkzoneMapBuilder
{
    private const string ThemeSorterRoot = "Assets/ModernExteriors/ME_Theme_Sorter_32x32/";
    private const string TilesFolder = "Assets/Tiles/AshenDocks";
    private const string CratePrefabPath = "Assets/Prefabs/Crate.prefab";
    private const string EnemySpawnPrefabPath = "Assets/Prefabs/EnemySpawn.prefab";
    private const string CrateSpriteRelPath = "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Military_Tent_Box_Closed.png";

    private const int MapXMin = -14;
    private const int MapXMax = 33;
    private const int WaterYMin = 15;
    private const int WaterYMax = 22;
    private const int YardYMin = 23;
    private const int YardYMax = 43;

    [MenuItem("Tools/Darkzone/Build Ashen Docks Map")]
    public static void BuildMap()
    {
        GameObject darkzone = FindDarkzoneRoot();
        if (darkzone == null)
        {
            Debug.LogError("[DarkzoneMapBuilder] Could not find 'DARKZONE' root GameObject in the active scene.");
            return;
        }

        EnsureFolderPath(TilesFolder);

        // Clean up previous generated Map for idempotency
        Transform existingMap = darkzone.transform.Find("Map");
        if (existingMap != null)
        {
            Object.DestroyImmediate(existingMap.gameObject);
        }

        // Disable placeholder Border
        Transform border = darkzone.transform.Find("Border");
        if (border != null)
        {
            border.gameObject.SetActive(false);
        }

        // Create Map root at exact world (0, 0, 0)
        GameObject mapRoot = new GameObject("Map");
        mapRoot.transform.SetParent(darkzone.transform, false);
        mapRoot.transform.position = Vector3.zero;
        mapRoot.transform.rotation = Quaternion.identity;
        mapRoot.transform.localScale = Vector3.one;

        Grid grid = mapRoot.AddComponent<Grid>();
        grid.cellSize = new Vector3(1f, 1f, 0f);
        grid.cellGap = Vector3.zero;
        grid.cellLayout = GridLayout.CellLayout.Rectangle;

        Tilemap waterTilemap = CreateTilemapLayer(mapRoot.transform, "WaterTilemap", -20);
        Tilemap groundTilemap = CreateTilemapLayer(mapRoot.transform, "GroundTilemap", -15);
        Tilemap detailTilemap = CreateTilemapLayer(mapRoot.transform, "DetailTilemap", -10);

        Transform perimeterRoot = CreateChildGroup(mapRoot.transform, "Perimeter");
        Transform piersRoot = CreateChildGroup(mapRoot.transform, "PiersAndHarbor");
        Transform propsRoot = CreateChildGroup(mapRoot.transform, "Props");
        Transform collidersRoot = CreateChildGroup(mapRoot.transform, "Colliders");

        PaintWater(waterTilemap);
        PaintGroundAndSidewalks(groundTilemap);
        PaintRoadDetails(detailTilemap);
        BuildPerimeter(perimeterRoot);
        BuildPiersAndHarbor(piersRoot);
        BuildPropsAndCover(propsRoot);
        BuildPerimeterAndPierColliders(collidersRoot);
        UpdateGameplayObjects(darkzone.transform);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(darkzone.scene);
        Debug.Log("[DarkzoneMapBuilder] Successfully built 'Ashen Docks' map inside DARKZONE.");
    }

    private static GameObject FindDarkzoneRoot()
    {
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (GameObject root in activeScene.GetRootGameObjects())
        {
            if (root.name == "DARKZONE")
                return root;
        }
        return GameObject.Find("DARKZONE");
    }

    private static void EnsureFolderPath(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;

        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }

    private static Sprite LoadSprite(string relativePathUnderThemeSorter)
    {
        string fullPath = ThemeSorterRoot + relativePathUnderThemeSorter;
        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fullPath);
        if (subAssets != null && subAssets.Length > 0)
        {
            Sprite best = null;
            float bestArea = -1f;
            foreach (Object obj in subAssets)
            {
                if (obj is Sprite spr)
                {
                    float area = spr.rect.width * spr.rect.height;
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = spr;
                    }
                }
            }
            if (best != null)
                return best;
        }

        Sprite direct = AssetDatabase.LoadAssetAtPath<Sprite>(fullPath);
        if (direct != null)
            return direct;

        Debug.LogError($"[DarkzoneMapBuilder] Failed to load sprite at '{fullPath}'.");
        return null;
    }

    private static Tile GetOrCreateTile(string tileName, string relativeSpritePath)
    {
        string assetPath = $"{TilesFolder}/{tileName}.asset";
        Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
        if (tile == null)
        {
            tile = ScriptableObject.CreateInstance<Tile>();
            AssetDatabase.CreateAsset(tile, assetPath);
        }

        tile.sprite = LoadSprite(relativeSpritePath);
        tile.colliderType = Tile.ColliderType.None;
        tile.color = Color.white;
        EditorUtility.SetDirty(tile);
        return tile;
    }

    private static Tilemap CreateTilemapLayer(Transform parent, string name, int sortingOrder)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        Tilemap tilemap = go.AddComponent<Tilemap>();
        TilemapRenderer renderer = go.AddComponent<TilemapRenderer>();
        renderer.sortingLayerName = "Default";
        renderer.sortingOrder = sortingOrder;
        return tilemap;
    }

    private static Transform CreateChildGroup(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        return go.transform;
    }

    // ── Tilemap Painting ─────────────────────────────────────────────────

    private static void PaintWater(Tilemap waterTilemap)
    {
        Tile deepWater = GetOrCreateTile("DeepWater", "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Deep_Water_1_9.png");
        Tile waveTransition = GetOrCreateTile("WaveTransition", "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Deep_Water_1_2.png");
        Tile shallowWater = GetOrCreateTile("ShallowWater", "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Deep_Water_1_22.png");

        for (int x = MapXMin; x <= MapXMax; x++)
        {
            for (int y = WaterYMin; y <= 16; y++)
                waterTilemap.SetTile(new Vector3Int(x, y, 0), deepWater);

            waterTilemap.SetTile(new Vector3Int(x, 17, 0), waveTransition);

            for (int y = 18; y <= WaterYMax; y++)
                waterTilemap.SetTile(new Vector3Int(x, y, 0), shallowWater);
        }
    }

    private struct SidewalkTileSet
    {
        public Tile fill;
        public Tile north;
        public Tile south;
        public Tile west;
        public Tile east;
        public Tile nw;
        public Tile ne;
        public Tile sw;
        public Tile se;
    }

    private static SidewalkTileSet LoadSidewalk3Set()
    {
        const string prefix = "2_City_Terrains_Singles_32x32/ME_Singles_City_Terrains_32x32_Sidewalk_3_";
        return new SidewalkTileSet
        {
            fill = GetOrCreateTile("Sidewalk3_Fill", prefix + "9.png"),
            north = GetOrCreateTile("Sidewalk3_North", prefix + "2.png"),
            south = GetOrCreateTile("Sidewalk3_South", prefix + "6.png"),
            west = GetOrCreateTile("Sidewalk3_West", prefix + "8.png"),
            east = GetOrCreateTile("Sidewalk3_East", prefix + "4.png"),
            nw = GetOrCreateTile("Sidewalk3_NW", prefix + "1.png"),
            ne = GetOrCreateTile("Sidewalk3_NE", prefix + "3.png"),
            sw = GetOrCreateTile("Sidewalk3_SW", prefix + "7.png"),
            se = GetOrCreateTile("Sidewalk3_SE", prefix + "5.png"),
        };
    }

    private static void PaintGroundAndSidewalks(Tilemap groundTilemap)
    {
        Tile[] asphaltTiles = new Tile[8];
        for (int i = 0; i < 8; i++)
        {
            int varIdx = 16 + i;
            asphaltTiles[i] = GetOrCreateTile(
                $"Asphalt_{varIdx}",
                $"2_City_Terrains_Singles_32x32/ME_Singles_City_Terrains_32x32_Asphalt_1_Variation_{varIdx}.png");
        }

        for (int x = MapXMin; x <= MapXMax; x++)
        {
            for (int y = YardYMin; y <= YardYMax; y++)
            {
                int hash = Mathf.Abs((x * 73856093) ^ (y * 19349663)) % asphaltTiles.Length;
                groundTilemap.SetTile(new Vector3Int(x, y, 0), asphaltTiles[hash]);
            }
        }

        SidewalkTileSet sw = LoadSidewalk3Set();

        // 1. South Dockside Promenade (X = -14..33, Y = 23..25) + raised seawall edge at Y = 22
        PaintSidewalkRect(groundTilemap, sw, MapXMin, 23, MapXMax, 25, southOpenEdge: true);

        // 2. West Insertion Staging Pad (X = -13..-7, Y = 29..36)
        PaintSidewalkRect(groundTilemap, sw, -13, 29, -7, 36, southOpenEdge: false);

        // 3. North Command Outpost Pad (X = 7..22, Y = 37..41)
        PaintSidewalkRect(groundTilemap, sw, 7, 37, 22, 41, southOpenEdge: false);

        // 4. East Evac Helipad Plaza (X = 23..32, Y = 26..35)
        PaintSidewalkRect(groundTilemap, sw, 23, 26, 32, 35, southOpenEdge: false);
    }

    private static void PaintSidewalkRect(
        Tilemap groundTilemap,
        SidewalkTileSet sw,
        int xMin,
        int yMin,
        int xMax,
        int yMax,
        bool southOpenEdge)
    {
        if (southOpenEdge)
        {
            for (int x = xMin; x <= xMax; x++)
            {
                groundTilemap.SetTile(new Vector3Int(x, yMax, 0), sw.north);
                for (int y = yMin; y < yMax; y++)
                    groundTilemap.SetTile(new Vector3Int(x, y, 0), sw.fill);

                // Seawall south edge at yMin - 1 overlooking water
                groundTilemap.SetTile(new Vector3Int(x, yMin - 1, 0), sw.south);
            }
            return;
        }

        for (int x = xMin; x <= xMax; x++)
        {
            for (int y = yMin; y <= yMax; y++)
            {
                Tile t;
                if (x == xMin && y == yMax) t = sw.nw;
                else if (x == xMax && y == yMax) t = sw.ne;
                else if (x == xMin && y == yMin) t = sw.sw;
                else if (x == xMax && y == yMin) t = sw.se;
                else if (y == yMax) t = sw.north;
                else if (y == yMin) t = sw.south;
                else if (x == xMin) t = sw.west;
                else if (x == xMax) t = sw.east;
                else t = sw.fill;

                groundTilemap.SetTile(new Vector3Int(x, y, 0), t);
            }
        }
    }

    private static void PaintRoadDetails(Tilemap detailTilemap)
    {
        Tile roadDash = GetOrCreateTile(
            "Asphalt_RoadDash_H",
            "2_City_Terrains_Singles_32x32/ME_Singles_City_Terrains_32x32_Asphalt_1_Variation_2.png");

        // Horizontal road lane dashes along Y = 32 (skip Container_6 footprint X = 10..12 and CarWreck X = 0..3)
        for (int x = -6; x <= 20; x += 2)
        {
            if (x >= 10 && x <= 12) continue;
            detailTilemap.SetTile(new Vector3Int(x, 32, 0), roadDash);
        }
    }

    // ── Perimeter & Anchor Structures ────────────────────────────────────

    private static void BuildPerimeter(Transform parent)
    {
        const string wallMidPath = "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_External_Wall_Barbed_Wire_1_Middle.png";
        const string wallPillarPath = "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_External_Wall_Barbed_Wire_1_Pillar_1.png";

        // North barbed-wire wall across X = -13.5..32.5 at Y = 42.2, scale 0.5 (continuous wall + pillars over joints)
        for (int i = 0; i <= 46; i++)
        {
            float x = -13.5f + i;
            CreateSpriteObj(parent, $"NorthWall_Mid_{i}", wallMidPath, new Vector3(x, 42.2f, 0f), 0.5f, -3);
            if (i == 0 || i == 46 || i % 6 == 0)
            {
                CreateSpriteObj(parent, $"NorthWall_Pillar_{i}", wallPillarPath, new Vector3(x, 42.2f, 0f), 0.5f, -2);
            }
        }

        // West industrial fence (X = -13.5, Y = 23.5..40.5)
        const string westFenceMid = "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Fence_1_9.png";
        const string westFenceBottom = "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Fence_1_8.png";
        for (int y = 24; y <= 40; y++)
        {
            CreateSpriteObj(parent, $"WestFence_{y}", westFenceMid, new Vector3(-13.5f, y + 0.5f, 0f), 1f, -2);
        }
        CreateSpriteObj(parent, "WestFence_BottomCap", westFenceBottom, new Vector3(-13.5f, 23.5f, 0f), 1f, -2);

        // East industrial fence (X = 32.5, Y = 23.5..40.5)
        const string eastFenceMid = "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Fence_1_4.png";
        const string eastFenceBottom = "1_Terrains_and_Fences_Singles_32x32/ME_Singles_Terrains_and_Fences_32x32_Fence_1_6.png";
        for (int y = 24; y <= 40; y++)
        {
            CreateSpriteObj(parent, $"EastFence_{y}", eastFenceMid, new Vector3(32.5f, y + 0.5f, 0f), 1f, -2);
        }
        CreateSpriteObj(parent, "EastFence_BottomCap", eastFenceBottom, new Vector3(32.5f, 23.5f, 0f), 1f, -2);

        // Anchor military buildings (scale 0.5 to match SafeZone helicopter and 0.88-unit player)
        GameObject watchTower = CreateSpriteObj(
            parent, "WatchTower",
            "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Watch_Tower.png",
            new Vector3(-11.0f, 40.0f, 0f), 0.5f, -1);
        AddFootprintCollider(watchTower, 0.35f, 0.25f);

        GameObject bunker = CreateSpriteObj(
            parent, "CommandBunker",
            "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Bunker.png",
            new Vector3(11.5f, 39.8f, 0f), 0.5f, -1);
        AddFootprintCollider(bunker, 0.55f, 0.35f);

        GameObject tent = CreateSpriteObj(
            parent, "MilitaryTent_Black",
            "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Military_Tent_Black.png",
            new Vector3(19.0f, 40.2f, 0f), 0.5f, -1);
        AddFootprintCollider(tent, 0.55f, 0.35f);
    }

    // ── Piers & Harbor ───────────────────────────────────────────────────

    private static void BuildPiersAndHarbor(Transform parent)
    {
        BuildSingleTPier(parent, "WestPier", 0f);
        BuildSingleTPier(parent, "EastPier", 21f);

        // Pier props on West Pier
        GameObject westCrates = CreateSpriteObj(
            parent, "WestPier_Crates",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_Crates_4.png",
            new Vector3(-4.2f, 20.0f, 0f), 1f, -2);
        AddFootprintCollider(westCrates, 0.65f, 0.15f);

        GameObject westBarrels = CreateSpriteObj(
            parent, "WestPier_Barrels",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_Barrel_3.png",
            new Vector3(0.2f, 19.8f, 0f), 1f, -2);
        AddFootprintCollider(westBarrels, 0.65f, 0.15f);

        // Pier props on East Pier
        GameObject eastBarrels = CreateSpriteObj(
            parent, "EastPier_Barrels",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_Barrel_3.png",
            new Vector3(16.2f, 20.0f, 0f), 1f, -2);
        AddFootprintCollider(eastBarrels, 0.65f, 0.15f);

        GameObject eastCrates = CreateSpriteObj(
            parent, "EastPier_Crates",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_Crates_4.png",
            new Vector3(21.0f, 20.0f, 0f), 1f, -2);
        AddFootprintCollider(eastCrates, 0.65f, 0.15f);

        // Moored decorative boats in harbor water
        CreateSpriteObj(
            parent, "MooredBoat_Left",
            "10_Vehicles_Singles_32x32/ME_Singles_Vehicles_32x32_Boat_2_Right_1.png",
            new Vector3(5.5f, 19.2f, 0f), 1f, -5);

        CreateSpriteObj(
            parent, "MooredBoat_Right",
            "10_Vehicles_Singles_32x32/ME_Singles_Vehicles_32x32_Boat_3_Left_1.png",
            new Vector3(11.5f, 19.0f, 0f), 1f, -5);
    }

    private static void BuildSingleTPier(Transform parent, string prefix, float xOffset)
    {
        // Vertical gangway (64x32 = 2x1 units) at X = -2.0 + xOffset
        CreateSpriteObj(
            parent, $"{prefix}_Gangway_Top",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_11.png",
            new Vector3(-2.0f + xOffset, 22.0f, 0f), 1f, -12);

        CreateSpriteObj(
            parent, $"{prefix}_Gangway_Bottom",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_12.png",
            new Vector3(-2.0f + xOffset, 21.0f, 0f), 1f, -12);

        // Horizontal dock head centered at Y = 19.5 (covering Y = 18..21)
        CreateSpriteObj(
            parent, $"{prefix}_Head_LeftCap",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_1.png",
            new Vector3(-5.0f + xOffset, 19.5f, 0f), 1f, -11);

        CreateSpriteObj(
            parent, $"{prefix}_Head_Seg1",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_3.png",
            new Vector3(-3.5f + xOffset, 19.5f, 0f), 1f, -11);

        CreateSpriteObj(
            parent, $"{prefix}_Head_Seg2",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_4.png",
            new Vector3(-2.5f + xOffset, 19.5f, 0f), 1f, -11);

        CreateSpriteObj(
            parent, $"{prefix}_Head_Seg3",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_5.png",
            new Vector3(-1.5f + xOffset, 19.5f, 0f), 1f, -11);

        CreateSpriteObj(
            parent, $"{prefix}_Head_Seg4",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_6.png",
            new Vector3(-0.5f + xOffset, 19.5f, 0f), 1f, -11);

        CreateSpriteObj(
            parent, $"{prefix}_Head_RightCap",
            "11_Camping_Singles_32x32/ME_Singles_Camping_32x32_Pier_2.png",
            new Vector3(1.0f + xOffset, 19.5f, 0f), 1f, -11);
    }

    // ── Tactical Cover, Landmarks & Props ────────────────────────────────

    private static void BuildPropsAndCover(Transform parent)
    {
        // Evacuation Helipad (no collider, ground decal layer)
        CreateSpriteObj(
            parent, "EvacHelipad",
            "10_Vehicles_Singles_32x32/ME_Singles_Vehicles_32x32_Helicopter_Landing_Pad_1.png",
            new Vector3(27.5f, 30.5f, 0f), 0.5f, -10);

        // Shipping Containers
        AddCoverProp(parent, "Container_NW_Tan", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Container_1.png", new Vector3(-1.0f, 38.0f, 0f), 1f, 0.65f, 0.15f);
        AddCoverProp(parent, "Container_NC_Blue", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Container_3.png", new Vector3(4.5f, 38.0f, 0f), 1f, 0.65f, 0.15f);
        AddCoverProp(parent, "Container_SW_TanVert", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Container_5.png", new Vector3(-1.5f, 28.5f, 0f), 1f, 0.65f, 0.15f);
        AddCoverProp(parent, "Container_SC_Blue", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Container_2.png", new Vector3(4.5f, 28.0f, 0f), 1f, 0.65f, 0.15f);
        AddCoverProp(parent, "Container_Center_BlueVert", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Container_6.png", new Vector3(11.5f, 32.0f, 0f), 1f, 0.65f, 0.15f);
        AddCoverProp(parent, "Container_NE_Tan", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Container_4.png", new Vector3(26.5f, 38.5f, 0f), 1f, 0.65f, 0.15f);

        // Car Wreck
        AddCoverProp(parent, "CarWreck_Center", "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Car_Wreck_1.png", new Vector3(2.0f, 33.2f, 0f), 1f, 0.65f, 0.15f);

        // Sandbags
        const string sandbagPath = "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Sandbag_Pile_Horizontal.png";
        AddCoverProp(parent, "Sandbags_North", sandbagPath, new Vector3(8.0f, 35.0f, 0f), 0.7f, 0.65f, 0.1f);
        AddCoverProp(parent, "Sandbags_South", sandbagPath, new Vector3(16.0f, 29.0f, 0f), 0.7f, 0.65f, 0.1f);
        AddCoverProp(parent, "Sandbags_East", sandbagPath, new Vector3(22.0f, 33.5f, 0f), 0.7f, 0.65f, 0.1f);

        // Traffic Barriers
        const string barrierPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Traffic_Barrier_1.png";
        AddCoverProp(parent, "TrafficBarrier_WestNorth", barrierPath, new Vector3(-6.5f, 34.5f, 0f), 1f, 0.75f, 0.05f);
        AddCoverProp(parent, "TrafficBarrier_WestSouth", barrierPath, new Vector3(-6.5f, 30.0f, 0f), 1f, 0.75f, 0.05f);
        AddCoverProp(parent, "TrafficBarrier_East", barrierPath, new Vector3(22.0f, 28.0f, 0f), 1f, 0.75f, 0.05f);

        // Barrels
        const string barrelPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Barrel_3.png";
        AddCoverProp(parent, "Barrels_NW", barrelPath, new Vector3(-4.5f, 36.5f, 0f), 1f, 0.65f, 0.1f);
        AddCoverProp(parent, "Barrels_South", barrelPath, new Vector3(8.5f, 27.5f, 0f), 1f, 0.65f, 0.1f);
        AddCoverProp(parent, "Barrels_North", barrelPath, new Vector3(15.0f, 36.0f, 0f), 1f, 0.65f, 0.1f);
        AddCoverProp(parent, "Barrels_SE", barrelPath, new Vector3(23.5f, 25.8f, 0f), 1f, 0.65f, 0.1f);

        // Dumpsters
        const string dumpsterPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Dumpster_1.png";
        AddCoverProp(parent, "Dumpster_SW", dumpsterPath, new Vector3(-8.2f, 26.8f, 0f), 1f, 0.65f, 0.1f);
        AddCoverProp(parent, "Dumpster_South", dumpsterPath, new Vector3(10.5f, 26.2f, 0f), 1f, 0.65f, 0.1f);

        // Worksite Light Towers
        const string lightTowerPath = "8_Worksite_Singles_32x32/ME_Singles_Worksite_32x32_Light_Tower_1.png";
        AddCoverProp(parent, "LightTower_WestGate", lightTowerPath, new Vector3(-7.5f, 36.5f, 0f), 0.85f, 0.45f, 0.2f);
        AddCoverProp(parent, "LightTower_Helipad", lightTowerPath, new Vector3(23.5f, 35.2f, 0f), 0.85f, 0.45f, 0.2f);

        // Stacked Construction Material
        AddCoverProp(parent, "StackedMaterial_NE", "8_Worksite_Singles_32x32/ME_Singles_Worksite_32x32_Stacked_Material_1.png", new Vector3(29.5f, 35.5f, 0f), 1f, 0.65f, 0.1f);

        // Street Lamps along Dockside Promenade (small 0.5x0.5 base collider)
        const string lampPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Street_Lamp_1.png";
        float[] lampXs = { -10.5f, 2.5f, 12.5f, 26.5f };
        for (int i = 0; i < lampXs.Length; i++)
        {
            GameObject lamp = CreateSpriteObj(parent, $"StreetLamp_{i + 1}", lampPath, new Vector3(lampXs[i], 25.8f, 0f), 1f, -2);
            BoxCollider2D col = lamp.AddComponent<BoxCollider2D>();
            col.isTrigger = false;
            col.size = new Vector2(0.5f, 0.5f);
            float h = lamp.GetComponent<SpriteRenderer>().sprite.bounds.size.y;
            col.offset = new Vector2(0f, -h * 0.5f + 0.25f);
        }

        // Danger Signs (decorative)
        const string dangerSignPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Danger_Sign_1.png";
        CreateSpriteObj(parent, "DangerSign_WestGate", dangerSignPath, new Vector3(-6.5f, 36.2f, 0f), 1f, -2);
        CreateSpriteObj(parent, "DangerSign_Helipad", dangerSignPath, new Vector3(22.5f, 31.8f, 0f), 1f, -2);

        // Barbed Wire near perimeter corners (low obstacle/visual)
        const string barbedWirePath = "23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Barbed_Wire_1_Horizontal.png";
        GameObject bw1 = CreateSpriteObj(parent, "BarbedWire_NW", barbedWirePath, new Vector3(-7.0f, 40.6f, 0f), 1f, -5);
        AddFootprintCollider(bw1, 0.65f, 0.05f);
        GameObject bw2 = CreateSpriteObj(parent, "BarbedWire_NE", barbedWirePath, new Vector3(30.0f, 40.6f, 0f), 1f, -5);
        AddFootprintCollider(bw2, 0.65f, 0.05f);

        // Ground Weathering Decals (NO colliders)
        const string manholePath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Manhole_1.png";
        CreateSpriteObj(parent, "Manhole_1", manholePath, new Vector3(-4.0f, 32.0f, 0f), 1f, -10);
        CreateSpriteObj(parent, "Manhole_2", manholePath, new Vector3(7.5f, 32.0f, 0f), 1f, -10);
        CreateSpriteObj(parent, "Manhole_3", manholePath, new Vector3(18.5f, 32.0f, 0f), 1f, -10);

        const string holesPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Holes_1.png";
        CreateSpriteObj(parent, "AsphaltCracks_1", holesPath, new Vector3(0.5f, 31.3f, 0f), 1f, -10);
        CreateSpriteObj(parent, "AsphaltCracks_2", holesPath, new Vector3(14.5f, 33.8f, 0f), 1f, -10);
        CreateSpriteObj(parent, "AsphaltCracks_3", holesPath, new Vector3(19.5f, 27.2f, 0f), 1f, -10);

        // Scrap Metal Piles
        const string scrapPath = "3_City_Props_Singles_32x32/ME_Singles_City_Props_32x32_Scrap_Metal_Pile_1.png";
        GameObject scrap1 = CreateSpriteObj(parent, "ScrapPile_SW", scrapPath, new Vector3(-11.5f, 27.5f, 0f), 1f, -3);
        AddFootprintCollider(scrap1, 0.65f, 0.1f);
        GameObject scrap2 = CreateSpriteObj(parent, "ScrapPile_SE", scrapPath, new Vector3(30.5f, 26.5f, 0f), 1f, -3);
        AddFootprintCollider(scrap2, 0.65f, 0.1f);
    }

    private static GameObject CreateSpriteObj(
        Transform parent,
        string name,
        string relativeSpritePath,
        Vector3 worldPos,
        float scale,
        int sortingOrder)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.localScale = new Vector3(scale, scale, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = LoadSprite(relativeSpritePath);
        sr.sortingLayerName = "Default";
        sr.sortingOrder = sortingOrder;
        return go;
    }

    private static void AddCoverProp(
        Transform parent,
        string name,
        string relativeSpritePath,
        Vector3 worldPos,
        float scale,
        float colliderHeightFraction,
        float colliderXInset)
    {
        GameObject go = CreateSpriteObj(parent, name, relativeSpritePath, worldPos, scale, -2);
        AddFootprintCollider(go, colliderHeightFraction, colliderXInset);
    }

    private static void AddFootprintCollider(GameObject go, float heightFraction, float xInset)
    {
        SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;

        Vector2 spriteSize = sr.sprite.bounds.size;
        BoxCollider2D col = go.AddComponent<BoxCollider2D>();
        col.isTrigger = false;
        col.size = new Vector2(
            Mathf.Max(0.2f, spriteSize.x - xInset * 2f),
            Mathf.Max(0.2f, spriteSize.y * heightFraction));
        col.offset = new Vector2(0f, -spriteSize.y * (1f - heightFraction) * 0.5f);
    }

    // ── Perimeter, Seawall & Pier Colliders ──────────────────────────────

    private static void BuildPerimeterAndPierColliders(Transform parent)
    {
        // Outer Perimeter
        CreateColliderBox(parent, "Perimeter_North", new Vector2(9.5f, 42.2f), new Vector2(48.0f, 1.8f));
        CreateColliderBox(parent, "Perimeter_West", new Vector2(-13.8f, 32.5f), new Vector2(0.8f, 20.0f));
        CreateColliderBox(parent, "Perimeter_East", new Vector2(32.8f, 32.5f), new Vector2(0.8f, 20.0f));

        // Seawall along Y = 22.0 leaving openings at West Pier (X = -3..-1) and East Pier (X = 18..20)
        // West seawall: X = -14..-3 -> width 11, center -8.5
        CreateColliderBox(parent, "Seawall_West", new Vector2(-8.5f, 22.0f), new Vector2(11.0f, 1.0f));
        // Center seawall: X = -1..18 -> width 19, center 8.5
        CreateColliderBox(parent, "Seawall_Center", new Vector2(8.5f, 22.0f), new Vector2(19.0f, 1.0f));
        // East seawall: X = 20..34 -> width 14, center 27.0
        CreateColliderBox(parent, "Seawall_East", new Vector2(27.0f, 22.0f), new Vector2(14.0f, 1.0f));

        // Pier water-edge guardrails
        CreatePierGuardrails(parent, "WestPier", 0f);
        CreatePierGuardrails(parent, "EastPier", 21f);
    }

    private static void CreatePierGuardrails(Transform parent, string prefix, float xOffset)
    {
        // Gangway spans X = -3..-1 (+xOffset), Y = 21..22.5
        CreateColliderBox(parent, $"{prefix}_Gangway_LeftRail", new Vector2(-3.2f + xOffset, 21.5f), new Vector2(0.4f, 1.5f));
        CreateColliderBox(parent, $"{prefix}_Gangway_RightRail", new Vector2(-0.8f + xOffset, 21.5f), new Vector2(0.4f, 1.5f));

        // Dock head spans X = -6..2 (+xOffset), Y = 18..21
        CreateColliderBox(parent, $"{prefix}_Head_SouthRail", new Vector2(-2.0f + xOffset, 17.8f), new Vector2(8.4f, 0.5f));
        CreateColliderBox(parent, $"{prefix}_Head_WestRail", new Vector2(-6.2f + xOffset, 19.5f), new Vector2(0.5f, 3.6f));
        CreateColliderBox(parent, $"{prefix}_Head_EastRail", new Vector2(2.2f + xOffset, 19.5f), new Vector2(0.5f, 3.6f));
        // North edges of dock head left and right of gangway
        CreateColliderBox(parent, $"{prefix}_Head_NorthLeftRail", new Vector2(-4.5f + xOffset, 21.1f), new Vector2(3.0f, 0.4f));
        CreateColliderBox(parent, $"{prefix}_Head_NorthRightRail", new Vector2(0.5f + xOffset, 21.1f), new Vector2(3.0f, 0.4f));
    }

    private static void CreateColliderBox(Transform parent, string name, Vector2 worldCenter, Vector2 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(worldCenter.x, worldCenter.y, 0f);
        BoxCollider2D col = go.AddComponent<BoxCollider2D>();
        col.isTrigger = false;
        col.size = size;
    }

    // ── Gameplay Objects Preservation & Placement ────────────────────────

    private static void UpdateGameplayObjects(Transform darkzoneTransform)
    {
        // ZoneEnter2
        Transform zoneEnter2 = darkzoneTransform.Find("ZoneEnter2");
        if (zoneEnter2 != null)
        {
            zoneEnter2.position = new Vector3(-10.0f, 32.5f, 0f);
            SpriteRenderer sr = zoneEnter2.GetComponent<SpriteRenderer>();
            if (sr != null) sr.enabled = false;
        }
        else
        {
            Debug.LogWarning("[DarkzoneMapBuilder] Could not find 'DARKZONE/ZoneEnter2'.");
        }

        // ZoneEvac
        Transform zoneEvac = darkzoneTransform.Find("ZoneEvac");
        if (zoneEvac != null)
        {
            zoneEvac.position = new Vector3(27.5f, 30.5f, 0f);
            SpriteRenderer sr = zoneEvac.GetComponent<SpriteRenderer>();
            if (sr != null) sr.enabled = false;

            BoxCollider2D col = zoneEvac.GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                col.offset = Vector2.zero;
                col.size = new Vector2(4.8f, 3.8f);
            }
        }
        else
        {
            Debug.LogWarning("[DarkzoneMapBuilder] Could not find 'DARKZONE/ZoneEvac'.");
        }

        // Sector & Wave Wiring
        if (darkzoneTransform.GetComponent<DarkzoneWaveManager>() == null)
            darkzoneTransform.gameObject.AddComponent<DarkzoneWaveManager>();

        ZoneSectorRoot sectorRoot = darkzoneTransform.GetComponent<ZoneSectorRoot>() ?? darkzoneTransform.gameObject.AddComponent<ZoneSectorRoot>();
        ZoneData zone01 = AssetDatabase.LoadAssetAtPath<ZoneData>("Assets/Zones/Zone_01.asset");
        if (zone01 != null)
            sectorRoot.ZoneData = zone01;

        // Loot Crates (Wave-locked: 5, 15, 25, 35)
        Sprite crateSprite = LoadSprite(CrateSpriteRelPath);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate", CratePrefabPath), new Vector3(1.5f, 39.2f, 0f), crateSprite, 5);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate (1)", CratePrefabPath), new Vector3(13.5f, 37.8f, 0f), crateSprite, 15);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate (2)", CratePrefabPath), new Vector3(18.5f, 19.8f, 0f), crateSprite, 25);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate (3)", CratePrefabPath), new Vector3(-6.0f, 26.8f, 0f), crateSprite, 35);

        // Enemy Spawners
        ConfigureSpawner(GetOrInstantiateChild(darkzoneTransform, "EnemySpawn", EnemySpawnPrefabPath), new Vector3(5.0f, 33.5f, 0f), 11f);
        ConfigureSpawner(GetOrInstantiateChild(darkzoneTransform, "EnemySpawn_Outpost", EnemySpawnPrefabPath), new Vector3(16.0f, 33.5f, 0f), 12f);
        ConfigureSpawner(GetOrInstantiateChild(darkzoneTransform, "EnemySpawn_Evac", EnemySpawnPrefabPath), new Vector3(24.5f, 26.8f, 0f), 10f);
    }

    private static GameObject GetOrInstantiateChild(Transform parent, string childName, string prefabPath)
    {
        Transform existing = parent.Find(childName);
        if (existing != null)
            return existing.gameObject;

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[DarkzoneMapBuilder] Prefab not found at '{prefabPath}' for '{childName}'.");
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
            {
                waveProp.intValue = Mathf.Max(1, requiredWave);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    private static void ConfigureSpawner(GameObject spawnerObj, Vector3 worldPos, float detectionRange)
    {
        if (spawnerObj == null) return;

        spawnerObj.transform.position = worldPos;
        EnemySpawner spawner = spawnerObj.GetComponent<EnemySpawner>();
        if (spawner != null)
        {
            SerializedObject so = new SerializedObject(spawner);
            SerializedProperty prop = so.FindProperty("detectionRange");
            if (prop != null)
            {
                prop.floatValue = detectionRange;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
