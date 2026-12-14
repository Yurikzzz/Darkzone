using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Builds the Stage 3 Hospital Exterior Darkzone arena inside Zone_03 using
/// MapGrid_Template (0.5 cellSize), Assets/Tiles tilesets, and Hospital/Residential prop prefabs.
/// </summary>
public static class HospitalMapBuilder
{
    private const string MapTemplatePath = "Assets/Tiles/MapGrid_Template.prefab";
    private const string TilesRoot = "Assets/Tiles";
    private const string PrefabsRoot = "Assets/Prefabs";
    private const string Zone03AssetPath = "Assets/Zones/Zone_03.asset";
    private const string CratePrefabPath = "Assets/Prefabs/Crate.prefab";
    private const string EnemySpawnPrefabPath = "Assets/Prefabs/EnemySpawn.prefab";
    private const string CommonEnemyPrefabPath = "Assets/Prefabs/CommonEnemy.prefab";
    private const string CrateSpritePath = "Assets/ModernExteriors/ME_Theme_Sorter_32x32/23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Military_Tent_Box_Closed.png";

    // Playable fence perimeter in local 0.5-unit grid cells around Zone_03 at (240, 0, 0)
    // 32 x 20 world units (X = 224.0..255.5, Y = -10.0..+9.5)
    private const int FenceXMin = -32;
    private const int FenceXMax = 31;
    private const int FenceYMin = -20;
    private const int FenceYMax = 19;

    // Horizontal road & surrounding scenery extension (X = 206.0..274.0) so highway continues off-screen on both sides
    private const int RoadExtXMin = -68;
    private const int RoadExtXMax = 67;

    [MenuItem("Tools/Darkzone/Build Hospital Map")]
    public static void BuildMap()
    {
        GameObject zone3 = FindZone03Root();
        if (zone3 == null)
        {
            Debug.LogError("[HospitalMapBuilder] Could not find 'Zone_03' root GameObject in the active scene.");
            return;
        }

        GameObject templatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapTemplatePath);
        if (templatePrefab == null)
        {
            Debug.LogError($"[HospitalMapBuilder] Missing map grid template at '{MapTemplatePath}'.");
            return;
        }

        ZoneSectorRoot sectorRoot = zone3.GetComponent<ZoneSectorRoot>() ?? zone3.AddComponent<ZoneSectorRoot>();
        ZoneData zone03 = AssetDatabase.LoadAssetAtPath<ZoneData>(Zone03AssetPath);
        if (zone03 != null)
            sectorRoot.ZoneData = zone03;

        // Remove previous generated Map for idempotency
        Transform existingMap = zone3.transform.Find("Map");
        if (existingMap != null)
            Object.DestroyImmediate(existingMap.gameObject);

        // Instantiate 0.5x0.5 MapGrid_Template at Zone_03 local origin (world 240, 0, 0)
        GameObject mapRoot = (GameObject)PrefabUtility.InstantiatePrefab(templatePrefab, zone3.transform);
        mapRoot.name = "Map";
        mapRoot.transform.localPosition = Vector3.zero;
        mapRoot.transform.localRotation = Quaternion.identity;
        mapRoot.transform.localScale = Vector3.one;

        Tilemap groundTilemap = GetRequiredTilemap(mapRoot.transform, "GroundTilemap");
        Tilemap pavementTilemap = GetRequiredTilemap(mapRoot.transform, "PavementTilemap");
        Tilemap detailTilemap = GetRequiredTilemap(mapRoot.transform, "DetailTilemap");
        Tilemap borderTilemap = GetRequiredTilemap(mapRoot.transform, "BorderTilemap");

        Transform propsRoot = CreateChildGroup(mapRoot.transform, "Props");
        Transform collidersRoot = CreateChildGroup(mapRoot.transform, "PerimeterColliders");

        PaintGround(groundTilemap);
        PaintPavements(pavementTilemap);
        PaintDetails(detailTilemap);
        PaintBordersAndColliders(borderTilemap, collidersRoot);
        PlaceHospitalProps(propsRoot);
        UpdateGameplayObjects(zone3.transform);

        Physics2D.SyncTransforms();
        EditorUtility.SetDirty(zone3);
        EditorSceneManager.MarkSceneDirty(zone3.scene);
        Debug.Log("[HospitalMapBuilder] Successfully built 'Hospital Exterior' arena inside Zone_03.");
    }

    private static GameObject FindZone03Root()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        foreach (GameObject root in activeScene.GetRootGameObjects())
        {
            if (root.name == "Zone_03")
                return root;
        }
        return GameObject.Find("Zone_03");
    }

    private static Tilemap GetRequiredTilemap(Transform mapRoot, string childName)
    {
        Transform child = mapRoot.Find(childName);
        Tilemap tm = child != null ? child.GetComponent<Tilemap>() : null;
        if (tm == null)
            Debug.LogError($"[HospitalMapBuilder] Missing Tilemap '{childName}' in MapGrid_Template.");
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
            Debug.LogError($"[HospitalMapBuilder] Missing tile asset at '{path}'.");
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
            Debug.LogError($"[HospitalMapBuilder] Missing prefab at '{path}'.");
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
        Tile asphaltClean = LoadTile("Grounds", "Ground_Asphalt_Clean");
        Tile[] asphaltVars = new Tile[8];
        for (int i = 0; i < 8; i++)
            asphaltVars[i] = LoadTile("Grounds", $"Ground_Asphalt_Var{i + 1}");

        // Fill base grass across full horizontal extension so off-screen sides show clean grass
        for (int gx = RoadExtXMin; gx <= RoadExtXMax; gx++)
        {
            for (int gy = FenceYMin; gy <= FenceYMax; gy++)
                groundTm.SetTile(new Vector3Int(gx, gy, 0), grassFill);
        }

        // Long horizontal road + sidewalk bed extending off-screen on both West and East
        PaintAsphaltRect(groundTm, RoadExtXMin, -16, RoadExtXMax, -5, asphaltClean, asphaltVars);
        // Driveway aprons bridging North Sidewalk openings cleanly into the Plaza and Parking Lot
        PaintAsphaltRect(groundTm, -20, -4, -13, -4, asphaltClean, asphaltVars);
        PaintAsphaltRect(groundTm, 10, -4, 17, -4, asphaltClean, asphaltVars);

        // Hospital Parking Lot bed (East side)
        PaintAsphaltRect(groundTm, 4, -3, 30, 6, asphaltClean, asphaltVars);
        PaintAsphaltRect(groundTm, 4, 7, 14, 12, asphaltClean, asphaltVars);

        // Hospital ER / Ambulance Apron (West side)
        PaintAsphaltRect(groundTm, -31, -3, -21, 12, asphaltClean, asphaltVars);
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
        Tile lightFill = LoadTile("Pavements", "Pavement_Light_Fill");
        Tile lightN = LoadTile("Pavements", "Pavement_Light_Curb_N");
        Tile lightS = LoadTile("Pavements", "Pavement_Light_Curb_S");
        Tile lightW = LoadTile("Pavements", "Pavement_Light_Curb_W");
        Tile lightE = LoadTile("Pavements", "Pavement_Light_Curb_E");
        Tile lightNW = LoadTile("Pavements", "Pavement_Light_Curb_NW");
        Tile lightNE = LoadTile("Pavements", "Pavement_Light_Curb_NE");
        Tile lightSW = LoadTile("Pavements", "Pavement_Light_Curb_SW");
        Tile lightSE = LoadTile("Pavements", "Pavement_Light_Curb_SE");
        Tile lightDrain1 = LoadTile("Pavements", "Pavement_Light_Drain_1");
        Tile lightDrain2 = LoadTile("Pavements", "Pavement_Light_Drain_2");

        // North Sidewalk (gy = -6..-4) in 3 segments leaving Hospital & Parking Lot driveway openings
        PaintNorthSidewalkSegment(pavementTm, RoadExtXMin, -21, openLeft: false, openRight: true, lightFill, lightS, lightE, lightSE, lightDrain1, lightDrain2);
        PaintNorthSidewalkSegment(pavementTm, -12, 9, openLeft: true, openRight: true, lightFill, lightS, lightW, lightE, lightSW, lightSE, lightDrain1, lightDrain2);
        PaintNorthSidewalkSegment(pavementTm, 18, RoadExtXMax, openLeft: true, openRight: false, lightFill, lightS, lightW, lightSW, lightDrain1, lightDrain2);

        // South Sidewalk (gy = -17..-15) continuously across entire road extension
        for (int gx = RoadExtXMin; gx <= RoadExtXMax; gx++)
        {
            pavementTm.SetTile(new Vector3Int(gx, -15, 0), lightN);
            pavementTm.SetTile(new Vector3Int(gx, -16, 0), lightFill);
            pavementTm.SetTile(new Vector3Int(gx, -17, 0), lightS);
        }

        // Hospital Front Plaza (gx = -22..3, gy = -3..13) connecting flush into Hospital Main Driveway
        for (int gx = -22; gx <= 3; gx++)
        {
            for (int gy = -3; gy <= 13; gy++)
            {
                bool isLeft = gx == -22;
                bool isRight = gx == 3;
                bool isTop = gy == 13;
                bool isBottom = gy == -3 && !(gx >= -20 && gx <= -13);

                Tile t = lightFill;
                if (isTop && isLeft) t = lightNW;
                else if (isTop && isRight) t = lightNE;
                else if (isBottom && isLeft) t = lightSW;
                else if (isBottom && isRight) t = lightSE;
                else if (isTop) t = lightN;
                else if (isBottom) t = lightS;
                else if (isLeft) t = lightW;
                else if (isRight) t = lightE;

                pavementTm.SetTile(new Vector3Int(gx, gy, 0), t);
            }
        }

        // Parking Lot Divider Curb (gx = 4) leaving wide pedestrian walkway at gy = 1..5
        Tile slateFill = LoadTile("Pavements", "Pavement_Slate_Fill");
        for (int gy = -3; gy <= 0; gy++)
            pavementTm.SetTile(new Vector3Int(4, gy, 0), slateFill);
        for (int gy = 6; gy <= 12; gy++)
            pavementTm.SetTile(new Vector3Int(4, gy, 0), slateFill);

        // NE Medevac Helipad Apron (gx = 15..30, gy = 7..18)
        Tile darkFill = LoadTile("Pavements", "Pavement_Dark_Fill");
        for (int gx = 15; gx <= 30; gx++)
        {
            for (int gy = 7; gy <= 18; gy++)
                pavementTm.SetTile(new Vector3Int(gx, gy, 0), darkFill);
        }
    }

    private static void PaintNorthSidewalkSegment(
        Tilemap tm, int gxMin, int gxMax, bool openLeft, bool openRight,
        Tile fill, Tile curbS, Tile edgeTile, Tile cornerTile, Tile drain1, Tile drain2)
    {
        if (openLeft && !openRight)
            PaintNorthSidewalkSegment(tm, gxMin, gxMax, true, false, fill, curbS, edgeTile, null, cornerTile, null, drain1, drain2);
        else
            PaintNorthSidewalkSegment(tm, gxMin, gxMax, false, openRight, fill, curbS, null, edgeTile, null, cornerTile, drain1, drain2);
    }

    private static void PaintNorthSidewalkSegment(
        Tilemap tm, int gxMin, int gxMax, bool openLeft, bool openRight,
        Tile fill, Tile curbS, Tile curbW, Tile curbE, Tile curbSW, Tile curbSE, Tile drain1, Tile drain2)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            bool atLeft = openLeft && gx == gxMin;
            bool atRight = openRight && gx == gxMax;

            Tile upper = atLeft ? curbW : (atRight ? curbE : fill);
            tm.SetTile(new Vector3Int(gx, -4, 0), upper);
            tm.SetTile(new Vector3Int(gx, -5, 0), upper);

            Tile bottom = curbS;
            if (atLeft && curbSW != null) bottom = curbSW;
            else if (atRight && curbSE != null) bottom = curbSE;
            else if (gx == -36 || gx == 0 || gx == 36) bottom = drain1;
            else if (gx == -54 || gx == 54) bottom = drain2;

            tm.SetTile(new Vector3Int(gx, -6, 0), bottom);
        }
    }

    private static void PaintDetails(Tilemap detailTm)
    {
        Tile dashH = LoadTile("Grounds", "Ground_RoadLine_Dash_H");
        Tile roadV = LoadTile("Grounds", "Ground_RoadLine_V1");
        Tile crossH = LoadTile("Pavements", "Pavement_Crosswalk_H_Mid");
        Tile crossV = LoadTile("Pavements", "Pavement_Crosswalk_V_Mid");

        // Long horizontal road center dashes across full extension (skip crosswalk bands)
        for (int gx = RoadExtXMin + 2; gx <= RoadExtXMax - 1; gx += 3)
        {
            if ((gx >= -24 && gx <= -20) || (gx >= 5 && gx <= 9))
                continue;
            detailTm.SetTile(new Vector3Int(gx, -11, 0), dashH);
        }

        // Pedestrian crosswalks across the hospital road
        int[] cwYs = { -14, -12, -10, -8 };
        foreach (int gy in cwYs)
        {
            detailTm.SetTile(new Vector3Int(-22, gy, 0), crossH);
            detailTm.SetTile(new Vector3Int(7, gy, 0), crossH);
        }

        // Driveway crosswalk markings across North sidewalk openings
        int[] hospDriveXs = { -19, -17, -15 };
        foreach (int gx in hospDriveXs)
            detailTm.SetTile(new Vector3Int(gx, -5, 0), crossV);

        int[] lotDriveXs = { 11, 13, 15 };
        foreach (int gx in lotDriveXs)
            detailTm.SetTile(new Vector3Int(gx, -5, 0), crossV);

        // Parking stall lines inside Hospital Parking Lot
        int[] upperLotXs = { 15, 20, 25, 30 };
        foreach (int gx in upperLotXs)
        {
            detailTm.SetTile(new Vector3Int(gx, 6, 0), roadV);
            detailTm.SetTile(new Vector3Int(gx, 5, 0), roadV);
        }

        int[] nwLotXs = { 6, 11 };
        foreach (int gx in nwLotXs)
        {
            detailTm.SetTile(new Vector3Int(gx, 10, 0), roadV);
            detailTm.SetTile(new Vector3Int(gx, 9, 0), roadV);
        }

        int[] lowerLotXs = { 20, 25, 30 };
        foreach (int gx in lowerLotXs)
        {
            detailTm.SetTile(new Vector3Int(gx, -1, 0), roadV);
            detailTm.SetTile(new Vector3Int(gx, -2, 0), roadV);
        }

        // Grass scatter details
        Tile[] details = {
            LoadTile("Grass", "Grass_Detail_Tuft_1"),
            LoadTile("Grass", "Grass_Detail_Tuft_2"),
            LoadTile("Grass", "Grass_Detail_Tuft_3"),
            LoadTile("Grass", "Grass_Detail_Tuft_4"),
            LoadTile("Grass", "Grass_Detail_DirtSpot_S"),
            LoadTile("Grass", "Grass_Detail_DirtSpot_L"),
        };

        ScatterGrassDetails(detailTm, RoadExtXMin + 1, -19, RoadExtXMax - 1, -18, details);
        ScatterGrassDetails(detailTm, -31, 14, 14, 18, details);
    }

    private static void ScatterGrassDetails(Tilemap detailTm, int gxMin, int gyMin, int gxMax, int gyMax, Tile[] details)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                if (CellHash(gx, gy, 11) == 0)
                {
                    Tile t = details[CellHash(gx + 19, gy + 29, details.Length)];
                    detailTm.SetTile(new Vector3Int(gx, gy, 0), t);
                }
            }
        }
    }

    private static void PaintBordersAndColliders(Tilemap borderTm, Transform collidersRoot)
    {
        Tile fenceNW = LoadTile("Borders", "Border_IronFence_NW");
        Tile fenceN = LoadTile("Borders", "Border_IronFence_N");
        Tile fenceNE = LoadTile("Borders", "Border_IronFence_NE");
        Tile fenceW = LoadTile("Borders", "Border_IronFence_W");
        Tile fenceE = LoadTile("Borders", "Border_IronFence_E");
        Tile fenceSW = LoadTile("Borders", "Border_IronFence_SW");
        Tile fenceS = LoadTile("Borders", "Border_IronFence_S");
        Tile fenceSE = LoadTile("Borders", "Border_IronFence_SE");
        Tile fenceWPost = LoadTile("Borders", "Border_IronFence_W_Post");
        Tile fenceEPost = LoadTile("Borders", "Border_IronFence_E_Post");

        // Corners
        borderTm.SetTile(new Vector3Int(FenceXMin, FenceYMax, 0), fenceNW);
        borderTm.SetTile(new Vector3Int(FenceXMax, FenceYMax, 0), fenceNE);
        borderTm.SetTile(new Vector3Int(FenceXMin, FenceYMin, 0), fenceSW);
        borderTm.SetTile(new Vector3Int(FenceXMax, FenceYMin, 0), fenceSE);

        // North and South continuous iron fence
        for (int gx = FenceXMin + 1; gx < FenceXMax; gx++)
        {
            borderTm.SetTile(new Vector3Int(gx, FenceYMax, 0), fenceN);
            borderTm.SetTile(new Vector3Int(gx, FenceYMin, 0), fenceS);
        }

        // West and East iron fence with clean openings for the horizontal road & sidewalks (gy = -17..-4)
        borderTm.SetTile(new Vector3Int(FenceXMin, -3, 0), fenceWPost);
        borderTm.SetTile(new Vector3Int(FenceXMax, -3, 0), fenceEPost);
        for (int gy = -2; gy < FenceYMax; gy++)
        {
            borderTm.SetTile(new Vector3Int(FenceXMin, gy, 0), fenceW);
            borderTm.SetTile(new Vector3Int(FenceXMax, gy, 0), fenceE);
        }

        borderTm.SetTile(new Vector3Int(FenceXMin, -19, 0), fenceW);
        borderTm.SetTile(new Vector3Int(FenceXMin, -18, 0), fenceWPost);
        borderTm.SetTile(new Vector3Int(FenceXMax, -19, 0), fenceE);
        borderTm.SetTile(new Vector3Int(FenceXMax, -18, 0), fenceEPost);

        TilemapCollider2D tmc = borderTm.GetComponent<TilemapCollider2D>();
        if (tmc != null) tmc.ProcessTilemapChanges();
        CompositeCollider2D cc = borderTm.GetComponent<CompositeCollider2D>();
        if (cc != null) cc.GenerateGeometry();

        // Leak-proof perimeter backup colliders along fence + vehicle roadblocks
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_North", new Vector2(240.0f, 9.75f), new Vector2(32.5f, 0.45f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_South", new Vector2(240.0f, -9.75f), new Vector2(32.5f, 0.45f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_WestNorth", new Vector2(224.20f, 4.10f), new Vector2(0.45f, 11.4f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_WestSouth", new Vector2(224.20f, -9.15f), new Vector2(0.45f, 1.5f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_EastNorth", new Vector2(255.80f, 4.10f), new Vector2(0.45f, 11.4f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_EastSouth", new Vector2(255.80f, -9.15f), new Vector2(0.45f, 1.5f));

        // Continuous vehicle-border blockers sealing the road & sidewalks at both ends
        CreatePerimeterColliderBox(collidersRoot, "RoadblockCollider_West", new Vector2(224.30f, -5.0f), new Vector2(1.6f, 7.6f));
        CreatePerimeterColliderBox(collidersRoot, "RoadblockCollider_East", new Vector2(255.70f, -5.0f), new Vector2(1.6f, 7.6f));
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

    // ── Hospital & Road Prop Placement ───────────────────────────────────

    private static void PlaceHospitalProps(Transform propsRoot)
    {
        // 1. Hospital Exterior & Triage Courtyard (NW / North-Center)
        SpawnProp(propsRoot, "Hospital", "Hospital_Building", "Hospital_Building_Main", new Vector2(232.0f, 6.8f));
        SpawnProp(propsRoot, "Hospital", "Hospital_BackupGenerator", "BackupGenerator_NW", new Vector2(226.4f, 7.6f));
        SpawnProp(propsRoot, "Hospital", "Hospital_PortableToilet", "PortableToilet_Triage", new Vector2(225.3f, 4.6f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TriageLight", "TriageLight_West", new Vector2(228.3f, 2.7f));
        SpawnProp(propsRoot, "Hospital", "Hospital_RecoveryBed", "RecoveryBed_Triage", new Vector2(226.0f, 1.8f));
        SpawnProp(propsRoot, "Hospital", "Hospital_FirstAidKit", "FirstAidKit_Triage", new Vector2(227.5f, 1.8f));
        SpawnProp(propsRoot, "Hospital", "Hospital_Ambulance", "Ambulance_ER_Dropoff", new Vector2(227.8f, -0.3f));
        SpawnProp(propsRoot, "Hospital", "Hospital_QuarantineBarricade", "Barricade_ER_Courtyard", new Vector2(229.8f, 0.8f));

        SpawnProp(propsRoot, "Hospital", "Hospital_LobbyPlant", "LobbyPlant_West", new Vector2(229.1f, 4.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_LobbyPlant", "LobbyPlant_East", new Vector2(234.9f, 4.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_WaterFountain", "WaterFountain_Plaza", new Vector2(235.8f, 5.2f));
        SpawnProp(propsRoot, "Hospital", "Hospital_WaitingBench", "WaitingBench_Plaza", new Vector2(236.6f, 2.8f));
        SpawnProp(propsRoot, "Hospital", "Hospital_WasteBin", "WasteBin_Plaza", new Vector2(238.1f, 2.7f));
        SpawnProp(propsRoot, "Hospital", "Hospital_InfoKiosk", "InfoKiosk_EastPlaza", new Vector2(238.6f, 7.6f));
        SpawnProp(propsRoot, "Hospital", "Hospital_Sign", "Hospital_Sign_Entrance", new Vector2(235.6f, -0.8f));
        SpawnProp(propsRoot, "Hospital", "Hospital_EntranceGate", "EntranceGate_PlazaEast", new Vector2(240.8f, 4.6f));

        SpawnProp(propsRoot, "Residential", "Residential_Tree", "Tree_Hospital_North", new Vector2(236.3f, 8.6f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "Tree_Hospital_West", new Vector2(225.3f, 0.2f));
        SpawnProp(propsRoot, "Residential", "Residential_Bush", "Bush_Hospital_1", new Vector2(228.5f, 6.8f));
        SpawnProp(propsRoot, "Residential", "Residential_Bush", "Bush_Hospital_2", new Vector2(235.6f, 7.2f));
        SpawnProp(propsRoot, "Residential", "Residential_Bush", "Bush_Hospital_3", new Vector2(240.5f, 8.8f));

        // 2. East Parking Lot & NE Medevac Pad
        SpawnProp(propsRoot, "Residential", "Residential_Helipad", "Medevac_Helipad", new Vector2(251.3f, 6.4f));
        SpawnProp(propsRoot, "Hospital", "Hospital_MedevacHeli", "Medevac_Helicopter", new Vector2(244.0f, 7.8f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TriageLight", "TriageLight_Helipad", new Vector2(246.7f, 8.2f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "Helipad_Cone_NW", new Vector2(247.9f, 8.9f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "Helipad_Cone_NE", new Vector2(254.7f, 8.9f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "Helipad_Cone_SW", new Vector2(247.9f, 3.9f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "Helipad_Cone_SE", new Vector2(254.7f, 3.9f));

        SpawnProp(propsRoot, "Hospital", "Hospital_SecurityBooth", "SecurityBooth_ParkingLot", new Vector2(243.4f, -0.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficBarrier", "TrafficBarrier_ParkingLot", new Vector2(245.1f, -1.2f));

        SpawnProp(propsRoot, "Residential", "Residential_Car", "LotCar_NW", new Vector2(244.5f, 4.1f));
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "LotWreck_NE", new Vector2(249.4f, 2.3f));
        SpawnProp(propsRoot, "Residential", "Residential_Car", "LotCar_East", new Vector2(253.5f, 2.3f));
        SpawnProp(propsRoot, "Residential", "Residential_Car", "LotCar_SE", new Vector2(252.8f, -0.5f));

        SpawnProp(propsRoot, "Residential", "Residential_ParkingMeter", "ParkingMeter_1", new Vector2(244.5f, 5.1f));
        SpawnProp(propsRoot, "Residential", "Residential_ParkingMeter", "ParkingMeter_2", new Vector2(249.4f, 3.2f));
        SpawnProp(propsRoot, "Residential", "Residential_ParkingMeter", "ParkingMeter_3", new Vector2(253.5f, 3.2f));

        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_Lot_Center", new Vector2(246.8f, 3.1f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_Lot_West", new Vector2(243.3f, 2.1f));
        SpawnProp(propsRoot, "Residential", "Residential_Dumpster", "Dumpster_Lot_East", new Vector2(254.6f, 0.8f));

        // 3. West Road Vehicle Border (broken-down cars & ambulances sealing West exit)
        SpawnProp(propsRoot, "Hospital", "Hospital_Ambulance", "WestBorder_Ambulance_N", new Vector2(224.6f, -3.7f));
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "WestBorder_CarWreck_Mid", new Vector2(225.1f, -5.5f));
        SpawnProp(propsRoot, "Hospital", "Hospital_Ambulance", "WestBorder_Ambulance_S", new Vector2(224.4f, -7.2f));
        SpawnProp(propsRoot, "Hospital", "Hospital_QuarantineBarricade", "WestBorder_Barricade_N", new Vector2(224.6f, -2.2f));
        SpawnProp(propsRoot, "Hospital", "Hospital_QuarantineBarricade", "WestBorder_Barricade_S", new Vector2(224.6f, -8.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "WestBorder_Cone_1", new Vector2(226.4f, -3.9f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "WestBorder_Cone_2", new Vector2(226.3f, -5.4f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "WestBorder_Cone_3", new Vector2(226.1f, -6.9f));
        SpawnProp(propsRoot, "Residential", "Residential_TrafficSign_NoEntry", "WestBorder_NoEntry", new Vector2(225.6f, -2.0f));

        // 4. East Road Vehicle Border (broken-down cars & ambulances sealing East exit)
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "EastBorder_CarWreck_N", new Vector2(255.0f, -3.6f));
        SpawnProp(propsRoot, "Hospital", "Hospital_Ambulance", "EastBorder_Ambulance_Mid", new Vector2(255.3f, -5.3f));
        SpawnProp(propsRoot, "Residential", "Residential_Car", "EastBorder_Car_S", new Vector2(255.0f, -7.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_QuarantineBarricade", "EastBorder_Barricade_N", new Vector2(255.4f, -2.2f));
        SpawnProp(propsRoot, "Hospital", "Hospital_QuarantineBarricade", "EastBorder_Barricade_S", new Vector2(255.4f, -8.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "EastBorder_Cone_1", new Vector2(253.6f, -3.7f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "EastBorder_Cone_2", new Vector2(253.5f, -5.4f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "EastBorder_Cone_3", new Vector2(253.7f, -7.0f));
        SpawnProp(propsRoot, "Residential", "Residential_TrafficSign_NoEntry", "EastBorder_NoEntry", new Vector2(254.4f, -2.0f));

        // 5. Off-Screen Highway Pileup & Roadside Scenery (West X=209..221, East X=259..271)
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "OffscreenWest_Wreck_1", new Vector2(220.6f, -4.4f));
        SpawnProp(propsRoot, "Hospital", "Hospital_Ambulance", "OffscreenWest_Ambulance", new Vector2(217.5f, -3.8f));
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "OffscreenWest_Wreck_2", new Vector2(214.8f, -6.2f));
        SpawnProp(propsRoot, "Residential", "Residential_Car", "OffscreenWest_Car", new Vector2(211.2f, -5.2f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "OffscreenWest_Cone", new Vector2(221.6f, -5.8f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "OffscreenWest_Lamp_N", new Vector2(219.5f, -1.9f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "OffscreenWest_Lamp_S", new Vector2(213.5f, -8.1f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenWest_Tree_1", new Vector2(221.0f, 2.2f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenWest_Tree_2", new Vector2(216.0f, 1.0f));
        SpawnProp(propsRoot, "Residential", "Residential_Bush", "OffscreenWest_Bush_S", new Vector2(219.0f, -9.1f));

        SpawnProp(propsRoot, "Hospital", "Hospital_Ambulance", "OffscreenEast_Ambulance", new Vector2(259.6f, -4.0f));
        SpawnProp(propsRoot, "Residential", "Residential_Car", "OffscreenEast_Car", new Vector2(261.2f, -7.0f));
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "OffscreenEast_Wreck_1", new Vector2(263.4f, -6.0f));
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "OffscreenEast_Wreck_2", new Vector2(268.6f, -4.4f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "OffscreenEast_Cone", new Vector2(258.5f, -5.6f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "OffscreenEast_Lamp_N", new Vector2(260.5f, -1.9f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "OffscreenEast_Lamp_S", new Vector2(266.5f, -8.1f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenEast_Tree_1", new Vector2(259.0f, 2.2f));
        SpawnProp(propsRoot, "Residential", "Residential_Tree", "OffscreenEast_Tree_2", new Vector2(264.0f, 1.0f));
        SpawnProp(propsRoot, "Residential", "Residential_Bush", "OffscreenEast_Bush_S", new Vector2(261.0f, -9.1f));

        // 6. Playable Road Cover, Sidewalk Furniture & South Grass Verge
        SpawnProp(propsRoot, "Residential", "Residential_CarWreck", "StreetWreck_Center", new Vector2(241.5f, -5.0f));
        SpawnProp(propsRoot, "Hospital", "Hospital_TrafficCone", "StreetCone_Center", new Vector2(240.1f, -4.9f));

        SpawnProp(propsRoot, "Residential", "Residential_BusStop", "BusStop_Hospital", new Vector2(238.5f, -8.4f));
        SpawnProp(propsRoot, "Hospital", "Hospital_WaitingBench", "Bench_SouthSidewalk", new Vector2(231.0f, -8.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_WasteBin", "WasteBin_South_1", new Vector2(232.6f, -8.1f));
        SpawnProp(propsRoot, "Hospital", "Hospital_WasteBin", "WasteBin_South_2", new Vector2(245.8f, -8.1f));

        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_North_1", new Vector2(228.8f, -1.9f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_North_2", new Vector2(239.2f, -1.9f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_North_3", new Vector2(250.5f, -1.9f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_South_1", new Vector2(234.8f, -8.2f));
        SpawnProp(propsRoot, "Residential", "Residential_LampPost", "LampPost_South_2", new Vector2(248.5f, -8.2f));

        SpawnProp(propsRoot, "Residential", "Residential_TrafficSign_Warning", "Sign_Warning_Hospital", new Vector2(229.6f, -2.1f));
        SpawnProp(propsRoot, "Residential", "Residential_TrafficSign_Turn", "Sign_Turn_ParkingLot", new Vector2(244.1f, -2.1f));

        Vector2[] southBushes = {
            new Vector2(227.5f, -9.2f), new Vector2(234.2f, -9.2f),
            new Vector2(243.5f, -9.2f), new Vector2(251.5f, -9.2f),
        };
        for (int i = 0; i < southBushes.Length; i++)
            SpawnProp(propsRoot, "Residential", "Residential_Bush", $"Bush_South_{i + 1}", southBushes[i]);
    }

    // ── Gameplay Objects Wiring & Placement ──────────────────────────────

    private static void UpdateGameplayObjects(Transform zone3Transform)
    {
        // SpawnPoint on the Hospital road in front of the main entrance
        Transform spawnPoint = zone3Transform.Find("SpawnPoint");
        if (spawnPoint != null)
            spawnPoint.position = new Vector3(232.0f, -5.0f, 0f);
        else
            Debug.LogWarning("[HospitalMapBuilder] Could not find 'Zone_03/SpawnPoint'.");

        // ExitTeleporter trigger centered on the NE Medevac Helipad
        Transform exitTeleporter = zone3Transform.Find("ExitTeleporter");
        if (exitTeleporter != null)
        {
            exitTeleporter.position = new Vector3(251.3f, 6.4f, 0f);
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
            Debug.LogWarning("[HospitalMapBuilder] Could not find 'Zone_03/ExitTeleporter'.");
        }

        // Remove any existing extra crates so strictly 4 remain
        var toRemove = new List<GameObject>();
        foreach (Transform ch in zone3Transform)
        {
            if (ch.name.StartsWith("Crate") && ch.name != "Crate" && ch.name != "Crate (1)" && ch.name != "Crate (2)" && ch.name != "Crate (3)")
                toRemove.Add(ch.gameObject);
        }
        foreach (GameObject go in toRemove)
            Object.DestroyImmediate(go);

        // Exactly 4 Crates (Waves 5, 15, 25, 35)
        Sprite crateSprite = LoadBestSprite(CrateSpritePath);
        ConfigureCrate(GetOrInstantiateChild(zone3Transform, "Crate", CratePrefabPath), new Vector3(227.3f, 4.6f, 0f), crateSprite, 5);
        ConfigureCrate(GetOrInstantiateChild(zone3Transform, "Crate (1)", CratePrefabPath), new Vector3(237.6f, 5.1f, 0f), crateSprite, 15);
        ConfigureCrate(GetOrInstantiateChild(zone3Transform, "Crate (2)", CratePrefabPath), new Vector3(247.5f, 1.0f, 0f), crateSprite, 25);
        ConfigureCrate(GetOrInstantiateChild(zone3Transform, "Crate (3)", CratePrefabPath), new Vector3(251.5f, -6.2f, 0f), crateSprite, 35);

        // 4 EnemySpawners wired with CommonEnemy.prefab
        GameObject commonEnemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CommonEnemyPrefabPath);
        ConfigureSpawner(GetOrInstantiateChild(zone3Transform, "EnemySpawn_RoadWest", EnemySpawnPrefabPath), new Vector3(228.5f, -5.0f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone3Transform, "EnemySpawn_RoadEast", EnemySpawnPrefabPath), new Vector3(248.5f, -5.0f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone3Transform, "EnemySpawn_ParkingLot", EnemySpawnPrefabPath), new Vector3(249.5f, 0.2f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone3Transform, "EnemySpawn_HospitalPlaza", EnemySpawnPrefabPath), new Vector3(234.5f, 1.8f, 0f), 12f, commonEnemyPrefab);
    }

    private static GameObject GetOrInstantiateChild(Transform parent, string childName, string prefabPath)
    {
        Transform existing = parent.Find(childName);
        if (existing != null)
            return existing.gameObject;

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[HospitalMapBuilder] Prefab not found at '{prefabPath}' for '{childName}'.");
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
