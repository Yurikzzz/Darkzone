using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Builds the Stage 1 Fourth Street Darkzone map inside DARKZONE using
/// MapGrid_Template (0.5 cellSize), Assets/Tiles tilesets, and Residential prop prefabs.
/// </summary>
public static class DarkzoneMapBuilder
{
    private const string MapTemplatePath = "Assets/Tiles/MapGrid_Template.prefab";
    private const string TilesRoot = "Assets/Tiles";
    private const string ResidentialPrefabsRoot = "Assets/Prefabs/Residential";
    private const string Zone01AssetPath = "Assets/Zones/Zone_01.asset";
    private const string CratePrefabPath = "Assets/Prefabs/Crate.prefab";
    private const string EnemySpawnPrefabPath = "Assets/Prefabs/EnemySpawn.prefab";
    private const string CrateSpritePath = "Assets/ModernExteriors/ME_Theme_Sorter_32x32/23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Military_Tent_Box_Closed.png";

    // 0.5-unit grid coordinates spanning X = -14..+34 (48 units), Y = 16..+44 (28 units)
    private const int FenceXMin = -28;
    private const int FenceXMax = 67;
    private const int FenceYMin = 32;
    private const int FenceYMax = 87;

    [MenuItem("Tools/Darkzone/Build Fourth Street Map")]
    public static void BuildMap()
    {
        GameObject darkzone = FindDarkzoneRoot();
        if (darkzone == null)
        {
            Debug.LogError("[DarkzoneMapBuilder] Could not find 'DARKZONE' root GameObject in the active scene.");
            return;
        }

        GameObject templatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapTemplatePath);
        if (templatePrefab == null)
        {
            Debug.LogError($"[DarkzoneMapBuilder] Missing map grid template at '{MapTemplatePath}'.");
            return;
        }

        // Remove previous generated Map for idempotency
        Transform existingMap = darkzone.transform.Find("Map");
        if (existingMap != null)
            Object.DestroyImmediate(existingMap.gameObject);

        // Disable placeholder Border
        Transform border = darkzone.transform.Find("Border");
        if (border != null)
            border.gameObject.SetActive(false);

        // Instantiate 0.5x0.5 MapGrid_Template anchored at world (0, 0, 0)
        GameObject mapRoot = (GameObject)PrefabUtility.InstantiatePrefab(templatePrefab, darkzone.transform);
        mapRoot.name = "Map";
        mapRoot.transform.position = Vector3.zero;
        mapRoot.transform.rotation = Quaternion.identity;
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
        PlaceResidentialProps(propsRoot);
        UpdateGameplayObjects(darkzone.transform);

        Physics2D.SyncTransforms();
        EditorUtility.SetDirty(darkzone);
        EditorSceneManager.MarkSceneDirty(darkzone.scene);
        Debug.Log("[DarkzoneMapBuilder] Successfully built 'Fourth Street' map inside DARKZONE.");
    }

    private static GameObject FindDarkzoneRoot()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        foreach (GameObject root in activeScene.GetRootGameObjects())
        {
            if (root.name == "DARKZONE")
                return root;
        }
        return GameObject.Find("DARKZONE");
    }

    private static Tilemap GetRequiredTilemap(Transform mapRoot, string childName)
    {
        Transform child = mapRoot.Find(childName);
        Tilemap tm = child != null ? child.GetComponent<Tilemap>() : null;
        if (tm == null)
            Debug.LogError($"[DarkzoneMapBuilder] Missing Tilemap '{childName}' in MapGrid_Template.");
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
            Debug.LogError($"[DarkzoneMapBuilder] Missing tile asset at '{path}'.");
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

    private static GameObject SpawnProp(Transform parent, string prefabName, string instanceName, Vector2 worldPos)
    {
        string path = $"{ResidentialPrefabsRoot}/{prefabName}.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError($"[DarkzoneMapBuilder] Missing Residential prefab at '{path}'.");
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

        // Fill base arena strictly within the iron fence perimeter
        for (int gx = FenceXMin; gx <= FenceXMax; gx++)
        {
            for (int gy = FenceYMin; gy <= FenceYMax; gy++)
                groundTm.SetTile(new Vector3Int(gx, gy, 0), grassFill);
        }

        // Paint Fourth Street road + sidewalk bed across the West-East fence span
        PaintAsphaltRect(groundTm, FenceXMin, 54, FenceXMax, 68, asphaltClean, asphaltVars);

        // Paint South-Central Parking Lot + East Helipad Plaza bed
        PaintAsphaltRect(groundTm, -25, 42, 64, 53, asphaltClean, asphaltVars);

        // Paint 9-slice Dirt Paths in North yards & South park
        Tile dpNW = LoadTile("Grass", "DirtPath_Edge_NW");
        Tile dpN = LoadTile("Grass", "DirtPath_Edge_N");
        Tile dpNE = LoadTile("Grass", "DirtPath_Edge_NE");
        Tile dpW = LoadTile("Grass", "DirtPath_Edge_W");
        Tile dpFill = LoadTile("Grass", "DirtPath_Fill");
        Tile dpE = LoadTile("Grass", "DirtPath_Edge_E");
        Tile dpSW = LoadTile("Grass", "DirtPath_Edge_SW");
        Tile dpS = LoadTile("Grass", "DirtPath_Edge_S");
        Tile dpSE = LoadTile("Grass", "DirtPath_Edge_SE");

        // North yards walkways connecting flush onto North sidewalk (open south edge at gy=69)
        PaintOpenBottomDirtRect(groundTm, -15, 69, -10, 79, dpNW, dpN, dpNE, dpW, dpFill, dpE);
        PaintOpenBottomDirtRect(groundTm, 11, 69, 18, 80, dpNW, dpN, dpNE, dpW, dpFill, dpE);
        PaintOpenBottomDirtRect(groundTm, 39, 69, 44, 78, dpNW, dpN, dpNE, dpW, dpFill, dpE);

        // South park walking trail + two connectors up into the Parking Lot
        Paint9SliceRect(groundTm, -21, 36, 55, 39, dpNW, dpN, dpNE, dpW, dpFill, dpE, dpSW, dpS, dpSE);
        PaintVerticalPathConnector(groundTm, -6, -3, 39, 41, dpW, dpFill, dpE);
        PaintVerticalPathConnector(groundTm, 28, 31, 39, 41, dpW, dpFill, dpE);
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

    private static void Paint9SliceRect(
        Tilemap tm,
        int gxMin, int gyMin, int gxMax, int gyMax,
        Tile nw, Tile n, Tile ne,
        Tile w, Tile fill, Tile e,
        Tile sw, Tile s, Tile se)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                Tile t;
                if (gx == gxMin && gy == gyMax) t = nw;
                else if (gx == gxMax && gy == gyMax) t = ne;
                else if (gx == gxMin && gy == gyMin) t = sw;
                else if (gx == gxMax && gy == gyMin) t = se;
                else if (gy == gyMax) t = n;
                else if (gy == gyMin) t = s;
                else if (gx == gxMin) t = w;
                else if (gx == gxMax) t = e;
                else t = fill;

                tm.SetTile(new Vector3Int(gx, gy, 0), t);
            }
        }
    }

    private static void PaintOpenBottomDirtRect(
        Tilemap tm,
        int gxMin, int gyMin, int gxMax, int gyMax,
        Tile nw, Tile n, Tile ne,
        Tile w, Tile fill, Tile e)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                Tile t;
                if (gx == gxMin && gy == gyMax) t = nw;
                else if (gx == gxMax && gy == gyMax) t = ne;
                else if (gy == gyMax) t = n;
                else if (gx == gxMin) t = w;
                else if (gx == gxMax) t = e;
                else t = fill;
                tm.SetTile(new Vector3Int(gx, gy, 0), t);
            }
        }
    }

    private static void PaintVerticalPathConnector(Tilemap tm, int gxMin, int gxMax, int gyMin, int gyMax, Tile w, Tile fill, Tile e)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                Tile t = gx == gxMin ? w : (gx == gxMax ? e : fill);
                tm.SetTile(new Vector3Int(gx, gy, 0), t);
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

        // North Sidewalk (gy = 65..68 across X = -13.5..+33.5; flush top edge against grass yards)
        for (int gx = -27; gx <= 66; gx++)
        {
            pavementTm.SetTile(new Vector3Int(gx, 68, 0), lightFill);
            pavementTm.SetTile(new Vector3Int(gx, 67, 0), lightFill);
            pavementTm.SetTile(new Vector3Int(gx, 66, 0), lightFill);

            Tile curbS = lightS;
            if (gx == -16 || gx == 16 || gx == 48) curbS = lightDrain1;
            else if (gx == 0 || gx == 32) curbS = lightDrain2;
            pavementTm.SetTile(new Vector3Int(gx, 65, 0), curbS);
        }

        // South Sidewalk (gy = 54..57) in 3 segments leaving 4-unit driveway openings at gx=-8..-1 and gx=26..33
        PaintSouthSidewalkSegment(pavementTm, -27, -9, openLeft: false, openRight: true, lightFill, lightN, lightS, lightW, lightE, lightNW, lightNE, lightSW, lightSE);
        PaintSouthSidewalkSegment(pavementTm, 0, 25, openLeft: true, openRight: true, lightFill, lightN, lightS, lightW, lightE, lightNW, lightNE, lightSW, lightSE);
        PaintSouthSidewalkSegment(pavementTm, 34, 64, openLeft: true, openRight: false, lightFill, lightN, lightS, lightW, lightE, lightNW, lightNE, lightSW, lightSE);

        // Parking Lot Slate Curbs & Raised Islands
        Tile slateNW = LoadTile("Pavements", "Pavement_Slate_Curb_NW");
        Tile slateN = LoadTile("Pavements", "Pavement_Slate_Curb_N");
        Tile slateNE = LoadTile("Pavements", "Pavement_Slate_Curb_NE");
        Tile slateW = LoadTile("Pavements", "Pavement_Slate_Curb_W");
        Tile slateFill = LoadTile("Pavements", "Pavement_Slate_Fill");
        Tile slateE = LoadTile("Pavements", "Pavement_Slate_Curb_E");
        Tile slateSW = LoadTile("Pavements", "Pavement_Slate_Curb_SW");
        Tile slateS = LoadTile("Pavements", "Pavement_Slate_Curb_S");
        Tile slateSE = LoadTile("Pavements", "Pavement_Slate_Curb_SE");

        for (int gy = 42; gy <= 53; gy++)
            pavementTm.SetTile(new Vector3Int(-25, gy, 0), slateFill);

        for (int gx = -24; gx <= 44; gx++)
        {
            if ((gx >= -6 && gx <= -3) || (gx >= 28 && gx <= 31))
                continue;
            pavementTm.SetTile(new Vector3Int(gx, 42, 0), slateFill);
        }

        Paint9SliceRect(pavementTm, -23, 46, -20, 48, slateNW, slateN, slateNE, slateW, slateFill, slateE, slateSW, slateS, slateSE);
        Paint9SliceRect(pavementTm, 38, 46, 41, 48, slateNW, slateN, slateNE, slateW, slateFill, slateE, slateSW, slateS, slateSE);

        // East Evac Helipad Plaza (clean solid Dark Pavement apron, X = 22.5..32.5, Y = 21.0..27.0)
        Tile darkFill = LoadTile("Pavements", "Pavement_Dark_Fill");
        for (int gx = 45; gx <= 64; gx++)
        {
            for (int gy = 42; gy <= 53; gy++)
                pavementTm.SetTile(new Vector3Int(gx, gy, 0), darkFill);
        }
    }

    private static void PaintSouthSidewalkSegment(
        Tilemap tm, int gxMin, int gxMax, bool openLeft, bool openRight,
        Tile fill, Tile n, Tile s, Tile w, Tile e, Tile nw, Tile ne, Tile sw, Tile se)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            bool atLeft = openLeft && gx == gxMin;
            bool atRight = openRight && gx == gxMax;

            tm.SetTile(new Vector3Int(gx, 57, 0), atLeft ? nw : (atRight ? ne : n));
            Tile mid = atLeft ? w : (atRight ? e : fill);
            tm.SetTile(new Vector3Int(gx, 56, 0), mid);
            tm.SetTile(new Vector3Int(gx, 55, 0), mid);
            tm.SetTile(new Vector3Int(gx, 54, 0), atLeft ? sw : (atRight ? se : s));
        }
    }

    private static void PaintDetails(Tilemap detailTm)
    {
        Tile dashH = LoadTile("Grounds", "Ground_RoadLine_Dash_H");
        Tile roadV = LoadTile("Grounds", "Ground_RoadLine_V1");
        Tile crossH = LoadTile("Pavements", "Pavement_Crosswalk_H_Mid");
        Tile crossV = LoadTile("Pavements", "Pavement_Crosswalk_V_Mid");

        // Fourth Street center road dashes (skip crosswalk bands)
        for (int gx = -24; gx <= 60; gx += 3)
        {
            if ((gx >= -14 && gx <= -10) || (gx >= 34 && gx <= 38))
                continue;
            detailTm.SetTile(new Vector3Int(gx, 61, 0), dashH);
        }

        // Pedestrian crosswalks across Fourth Street at X = -6.0 and X = +18.0
        int[] cwYs = { 64, 62, 60, 58 };
        foreach (int gy in cwYs)
        {
            detailTm.SetTile(new Vector3Int(-12, gy, 0), crossH);
            detailTm.SetTile(new Vector3Int(36, gy, 0), crossH);
        }

        // Driveway entrance crosswalks across South sidewalk openings
        int[] westDriveXs = { -7, -5, -3 };
        foreach (int gx in westDriveXs)
            detailTm.SetTile(new Vector3Int(gx, 55, 0), crossV);

        int[] eastDriveXs = { 27, 29, 31 };
        foreach (int gx in eastDriveXs)
            detailTm.SetTile(new Vector3Int(gx, 55, 0), crossV);

        // Parking stall lines
        int[] northStallXs = { -22, -17, -12, 3, 8, 13, 18, 23 };
        foreach (int gx in northStallXs)
        {
            detailTm.SetTile(new Vector3Int(gx, 52, 0), roadV);
            detailTm.SetTile(new Vector3Int(gx, 51, 0), roadV);
        }

        int[] southStallXs = { -22, -17, -12, -2, 3, 13, 18, 23, 33 };
        foreach (int gx in southStallXs)
        {
            detailTm.SetTile(new Vector3Int(gx, 44, 0), roadV);
            detailTm.SetTile(new Vector3Int(gx, 43, 0), roadV);
        }

        // Natural grass scatter details in North yards and South park
        Tile[] details = {
            LoadTile("Grass", "Grass_Detail_Tuft_1"),
            LoadTile("Grass", "Grass_Detail_Tuft_2"),
            LoadTile("Grass", "Grass_Detail_Tuft_3"),
            LoadTile("Grass", "Grass_Detail_Tuft_4"),
            LoadTile("Grass", "Grass_Detail_DirtSpot_S"),
            LoadTile("Grass", "Grass_Detail_DirtSpot_L"),
        };

        ScatterGrassDetails(detailTm, -26, 70, 65, 85, details);
        ScatterGrassDetails(detailTm, -26, 33, 65, 35, details);
    }

    private static void ScatterGrassDetails(Tilemap detailTm, int gxMin, int gyMin, int gxMax, int gyMax, Tile[] details)
    {
        for (int gx = gxMin; gx <= gxMax; gx++)
        {
            for (int gy = gyMin; gy <= gyMax; gy++)
            {
                // Skip dirt path columns
                if ((gx >= -16 && gx <= -9) || (gx >= 10 && gx <= 19) || (gx >= 38 && gx <= 45))
                    continue;
                if (CellHash(gx, gy, 13) == 0)
                {
                    Tile t = details[CellHash(gx + 17, gy + 31, details.Length)];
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

        borderTm.SetTile(new Vector3Int(FenceXMin, FenceYMax, 0), fenceNW);
        borderTm.SetTile(new Vector3Int(FenceXMax, FenceYMax, 0), fenceNE);
        borderTm.SetTile(new Vector3Int(FenceXMin, FenceYMin, 0), fenceSW);
        borderTm.SetTile(new Vector3Int(FenceXMax, FenceYMin, 0), fenceSE);

        for (int gx = FenceXMin + 1; gx < FenceXMax; gx++)
        {
            borderTm.SetTile(new Vector3Int(gx, FenceYMax, 0), fenceN);
            borderTm.SetTile(new Vector3Int(gx, FenceYMin, 0), fenceS);
        }

        for (int gy = FenceYMin + 1; gy < FenceYMax; gy++)
        {
            borderTm.SetTile(new Vector3Int(FenceXMin, gy, 0), fenceW);
            borderTm.SetTile(new Vector3Int(FenceXMax, gy, 0), fenceE);
        }

        TilemapCollider2D tmc = borderTm.GetComponent<TilemapCollider2D>();
        if (tmc != null) tmc.ProcessTilemapChanges();
        CompositeCollider2D cc = borderTm.GetComponent<CompositeCollider2D>();
        if (cc != null) cc.GenerateGeometry();

        // Continuous leak-proof perimeter backup colliders along the iron fence line
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_North", new Vector2(9.75f, 43.75f), new Vector2(48.5f, 0.45f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_South", new Vector2(9.75f, 16.25f), new Vector2(48.5f, 0.45f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_West", new Vector2(-13.85f, 30.0f), new Vector2(0.40f, 28.0f));
        CreatePerimeterColliderBox(collidersRoot, "FenceCollider_East", new Vector2(33.85f, 30.0f), new Vector2(0.40f, 28.0f));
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

    // ── Residential Prop Placement ───────────────────────────────────────

    private static void PlaceResidentialProps(Transform propsRoot)
    {
        // 1. North Suburban Yards (Y = 35.1..41.5)
        SpawnProp(propsRoot, "Residential_House_Suburban", "House_Suburban_NW", new Vector2(-9.8f, 40.8f));
        SpawnProp(propsRoot, "Residential_House_Suburban", "House_Suburban_Center", new Vector2(2.5f, 40.8f));
        SpawnProp(propsRoot, "Residential_House_Suburban", "House_Suburban_NE", new Vector2(23.8f, 40.8f));
        SpawnProp(propsRoot, "Residential_House_Ruined", "House_Ruined_North", new Vector2(13.2f, 40.8f));
        SpawnProp(propsRoot, "Residential_House_Ruined", "House_Ruined_East", new Vector2(30.2f, 40.8f));
        SpawnProp(propsRoot, "Residential_WoodShed", "WoodShed_West", new Vector2(-3.2f, 41.3f));
        SpawnProp(propsRoot, "Residential_WoodShed", "WoodShed_East", new Vector2(18.2f, 41.3f));

        SpawnProp(propsRoot, "Residential_Mailbox", "Mailbox_1", new Vector2(-8.2f, 35.1f));
        SpawnProp(propsRoot, "Residential_Mailbox", "Mailbox_2", new Vector2(4.2f, 35.1f));
        SpawnProp(propsRoot, "Residential_Mailbox", "Mailbox_3", new Vector2(22.2f, 35.1f));

        SpawnProp(propsRoot, "Residential_Generator", "Generator_NorthWest", new Vector2(0.0f, 40.5f));
        SpawnProp(propsRoot, "Residential_Generator", "Generator_NorthEast", new Vector2(26.5f, 40.5f));

        SpawnProp(propsRoot, "Residential_PicnicTable", "PicnicTable_WestYard", new Vector2(-12.2f, 37.6f));
        SpawnProp(propsRoot, "Residential_PicnicTable", "PicnicTable_EastYard", new Vector2(18.0f, 37.6f));

        SpawnProp(propsRoot, "Residential_Dumpster", "Dumpster_NorthYard", new Vector2(10.2f, 41.3f));
        SpawnProp(propsRoot, "Residential_TrashPile", "TrashPile_NorthYard", new Vector2(16.7f, 39.6f));
        SpawnProp(propsRoot, "Residential_TrashCan", "TrashCan_NorthYard_1", new Vector2(-7.8f, 39.2f));
        SpawnProp(propsRoot, "Residential_TrashCan", "TrashCan_NorthYard_2", new Vector2(4.8f, 39.2f));

        Vector2[] northTrees = {
            new Vector2(-12.4f, 41.4f), new Vector2(-1.2f, 41.5f),
            new Vector2(19.8f, 41.5f), new Vector2(32.3f, 41.4f),
        };
        for (int i = 0; i < northTrees.Length; i++)
            SpawnProp(propsRoot, "Residential_Tree", $"Tree_North_{i + 1}", northTrees[i]);

        Vector2[] northBushes = {
            new Vector2(-11.4f, 39.2f), new Vector2(-4.0f, 38.8f), new Vector2(5.0f, 37.2f),
            new Vector2(10.5f, 37.5f), new Vector2(26.8f, 38.2f), new Vector2(32.0f, 38.0f),
        };
        for (int i = 0; i < northBushes.Length; i++)
            SpawnProp(propsRoot, "Residential_Bush", $"Bush_North_{i + 1}", northBushes[i]);

        float[] frontFenceXs = {
            -12.4f, -11.5f, -10.6f,
            -1.2f, -0.3f, 0.6f,
            14.8f, 15.7f, 16.6f,
            27.5f, 28.4f, 29.3f,
        };
        for (int i = 0; i < frontFenceXs.Length; i++)
            SpawnProp(propsRoot, "Residential_Fence", $"YardFence_{i + 1}", new Vector2(frontFenceXs[i], 35.3f));

        // 2. Fourth Street & Sidewalks (Y = 27.8..34.3)
        // West Entry Roadblock
        SpawnProp(propsRoot, "Residential_TrafficSign_NoEntry", "Sign_NoEntry_WestN", new Vector2(-12.7f, 32.3f));
        SpawnProp(propsRoot, "Residential_TrafficSign_NoEntry", "Sign_NoEntry_WestS", new Vector2(-12.7f, 29.3f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Cone_WestBlock_1", new Vector2(-12.5f, 31.4f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Cone_WestBlock_2", new Vector2(-12.5f, 30.2f));
        SpawnProp(propsRoot, "Residential_TrafficCone_Fallen", "ConeFallen_WestBlock", new Vector2(-11.9f, 29.7f));

        // North Sidewalk Furniture
        float[] northLampXs = { -9.5f, -0.5f, 9.5f, 19.5f, 29.5f };
        for (int i = 0; i < northLampXs.Length; i++)
            SpawnProp(propsRoot, "Residential_LampPost", $"LampPost_North_{i + 1}", new Vector2(northLampXs[i], 34.2f));

        SpawnProp(propsRoot, "Residential_Hydrant", "Hydrant_1", new Vector2(-6.8f, 33.5f));
        SpawnProp(propsRoot, "Residential_Hydrant", "Hydrant_2", new Vector2(14.5f, 33.5f));
        SpawnProp(propsRoot, "Residential_PhoneBooth", "PhoneBooth_NorthSidewalk", new Vector2(2.2f, 34.3f));
        SpawnProp(propsRoot, "Residential_ElectricBox", "ElectricBox_NorthSidewalk", new Vector2(11.2f, 33.9f));
        SpawnProp(propsRoot, "Residential_Bench", "Bench_NorthSidewalk_1", new Vector2(-3.2f, 33.8f));
        SpawnProp(propsRoot, "Residential_Bench", "Bench_NorthSidewalk_2", new Vector2(21.8f, 33.8f));
        SpawnProp(propsRoot, "Residential_TrashCan", "TrashCan_NorthSidewalk_1", new Vector2(-2.0f, 33.6f));
        SpawnProp(propsRoot, "Residential_TrashCan", "TrashCan_NorthSidewalk_2", new Vector2(23.0f, 33.6f));
        SpawnProp(propsRoot, "Residential_TrafficSign_Warning", "Sign_Warning_West", new Vector2(-7.4f, 33.9f));
        SpawnProp(propsRoot, "Residential_TrafficSign_Warning", "Sign_Warning_East", new Vector2(16.8f, 33.9f));

        // Street Combat Cover & East Roadblock
        SpawnProp(propsRoot, "Residential_Car", "StreetCar_West", new Vector2(-3.5f, 31.8f));
        SpawnProp(propsRoot, "Residential_Car", "StreetCar_East", new Vector2(14.5f, 31.8f));
        SpawnProp(propsRoot, "Residential_CarWreck", "StreetWreck_Center", new Vector2(3.8f, 29.9f));
        SpawnProp(propsRoot, "Residential_CarWreck", "StreetWreck_East", new Vector2(22.2f, 29.9f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Cone_StreetWreck", new Vector2(2.3f, 29.7f));
        SpawnProp(propsRoot, "Residential_TrafficCone_Fallen", "ConeFallen_StreetWreck", new Vector2(5.3f, 29.6f));
        SpawnProp(propsRoot, "Residential_TrashPile", "TrashPile_EastRoad", new Vector2(25.0f, 32.0f));

        SpawnProp(propsRoot, "Residential_TrafficSign_NoEntry", "Sign_NoEntry_East", new Vector2(32.6f, 32.3f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Cone_EastBlock_1", new Vector2(32.5f, 31.1f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Cone_EastBlock_2", new Vector2(32.5f, 29.9f));

        // South Sidewalk Furniture
        SpawnProp(propsRoot, "Residential_BusStop", "BusStop_FourthSt", new Vector2(6.5f, 28.6f));
        SpawnProp(propsRoot, "Residential_Bench", "Bench_SouthSidewalk", new Vector2(9.0f, 28.1f));
        SpawnProp(propsRoot, "Residential_TrashCan", "TrashCan_SouthSidewalk", new Vector2(10.2f, 27.9f));
        SpawnProp(propsRoot, "Residential_TrafficSign_Turn", "Sign_Turn_WestDrive", new Vector2(-4.6f, 28.3f));
        SpawnProp(propsRoot, "Residential_TrafficSign_Turn", "Sign_Turn_EastDrive", new Vector2(12.4f, 28.3f));

        float[] southLampXs = { -7.5f, 1.5f, 17.8f };
        for (int i = 0; i < southLampXs.Length; i++)
            SpawnProp(propsRoot, "Residential_LampPost", $"LampPost_South_{i + 1}", new Vector2(southLampXs[i], 28.5f));

        // 3. Parking Lot (X = -12.5..+21.5, Y = 21.3..27.0)
        SpawnProp(propsRoot, "Residential_Car", "LotCar_N1", new Vector2(-9.8f, 26.0f));
        SpawnProp(propsRoot, "Residential_CarWreck", "LotWreck_N2", new Vector2(-7.2f, 26.0f));
        SpawnProp(propsRoot, "Residential_Car", "LotCar_N3", new Vector2(2.8f, 26.0f));
        SpawnProp(propsRoot, "Residential_Car", "LotCar_N4", new Vector2(10.2f, 26.0f));

        float[] meterXs = { -9.8f, -7.2f, 2.8f, 7.8f, 10.2f };
        for (int i = 0; i < meterXs.Length; i++)
            SpawnProp(propsRoot, "Residential_ParkingMeter", $"ParkingMeter_{i + 1}", new Vector2(meterXs[i], 26.9f));

        SpawnProp(propsRoot, "Residential_CarWreck", "LotWreck_S1", new Vector2(-9.8f, 22.1f));
        SpawnProp(propsRoot, "Residential_Car", "LotCar_S2", new Vector2(0.2f, 22.1f));
        SpawnProp(propsRoot, "Residential_CarWreck", "LotWreck_S3", new Vector2(7.8f, 22.1f));
        SpawnProp(propsRoot, "Residential_Car", "LotCar_S4", new Vector2(17.8f, 22.1f));

        SpawnProp(propsRoot, "Residential_Dumpster", "Dumpster_LotWest", new Vector2(-11.8f, 24.5f));
        SpawnProp(propsRoot, "Residential_Dumpster", "Dumpster_LotEast", new Vector2(21.0f, 26.3f));
        SpawnProp(propsRoot, "Residential_TrashPile", "TrashPile_LotSW", new Vector2(-11.4f, 22.2f));
        SpawnProp(propsRoot, "Residential_ElectricBox", "ElectricBox_LotNW", new Vector2(-12.1f, 26.2f));

        // 4. East Evac Helipad Plaza (X = 22.5..32.5, Y = 21.0..28.0)
        SpawnProp(propsRoot, "Residential_Helipad", "Evac_Helipad", new Vector2(27.5f, 24.6f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Helipad_Cone_NW", new Vector2(23.3f, 27.6f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Helipad_Cone_NE", new Vector2(31.7f, 27.6f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Helipad_Cone_SW", new Vector2(23.3f, 21.6f));
        SpawnProp(propsRoot, "Residential_TrafficCone", "Helipad_Cone_SE", new Vector2(31.7f, 21.6f));
        SpawnProp(propsRoot, "Residential_InfoSign", "InfoSign_Helipad", new Vector2(22.8f, 28.2f));
        SpawnProp(propsRoot, "Residential_Generator", "Generator_Helipad", new Vector2(32.1f, 24.6f));
        SpawnProp(propsRoot, "Residential_LampPost", "LampPost_Helipad_SW", new Vector2(22.8f, 21.8f));
        SpawnProp(propsRoot, "Residential_LampPost", "LampPost_Helipad_NE", new Vector2(32.2f, 28.3f));

        // 5. South Grass Park (Y = 17.2..20.5)
        SpawnProp(propsRoot, "Residential_WoodShed", "Park_WoodShed", new Vector2(-11.2f, 19.6f));

        Vector2[] parkTrees = {
            new Vector2(-12.3f, 17.7f), new Vector2(-3.8f, 17.6f), new Vector2(5.8f, 17.6f),
            new Vector2(16.2f, 17.6f), new Vector2(25.5f, 17.6f), new Vector2(32.0f, 17.7f),
        };
        for (int i = 0; i < parkTrees.Length; i++)
            SpawnProp(propsRoot, "Residential_Tree", $"Tree_Park_{i + 1}", parkTrees[i]);

        Vector2[] parkBushes = {
            new Vector2(-9.6f, 17.3f), new Vector2(1.2f, 17.4f), new Vector2(11.5f, 17.3f),
            new Vector2(21.0f, 17.4f), new Vector2(29.5f, 17.3f),
        };
        for (int i = 0; i < parkBushes.Length; i++)
            SpawnProp(propsRoot, "Residential_Bush", $"Bush_Park_{i + 1}", parkBushes[i]);

        SpawnProp(propsRoot, "Residential_Bench", "Park_Bench_1", new Vector2(-0.5f, 20.1f));
        SpawnProp(propsRoot, "Residential_Bench", "Park_Bench_2", new Vector2(11.5f, 20.1f));
        SpawnProp(propsRoot, "Residential_Bench", "Park_Bench_3", new Vector2(22.5f, 20.1f));
        SpawnProp(propsRoot, "Residential_TrashCan", "Park_TrashCan_1", new Vector2(0.7f, 20.0f));
        SpawnProp(propsRoot, "Residential_TrashCan", "Park_TrashCan_2", new Vector2(12.7f, 20.0f));
        SpawnProp(propsRoot, "Residential_PicnicTable", "Park_PicnicTable_1", new Vector2(3.2f, 18.2f));
        SpawnProp(propsRoot, "Residential_PicnicTable", "Park_PicnicTable_2", new Vector2(19.5f, 18.2f));
        SpawnProp(propsRoot, "Residential_InfoSign", "InfoSign_Park", new Vector2(-3.2f, 20.2f));
    }

    // ── Gameplay Objects Preservation & Placement ────────────────────────

    private static void UpdateGameplayObjects(Transform darkzoneTransform)
    {
        Transform zoneEnter2 = darkzoneTransform.Find("ZoneEnter2");
        if (zoneEnter2 != null)
        {
            zoneEnter2.position = new Vector3(-10.5f, 30.8f, 0f);
            SpriteRenderer sr = zoneEnter2.GetComponent<SpriteRenderer>();
            if (sr != null) sr.enabled = false;
        }
        else
        {
            Debug.LogWarning("[DarkzoneMapBuilder] Could not find 'DARKZONE/ZoneEnter2'.");
        }

        Transform zoneEvac = darkzoneTransform.Find("ZoneEvac");
        if (zoneEvac != null)
        {
            zoneEvac.position = new Vector3(27.5f, 24.9f, 0f);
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

        if (darkzoneTransform.GetComponent<DarkzoneWaveManager>() == null)
            darkzoneTransform.gameObject.AddComponent<DarkzoneWaveManager>();

        ZoneSectorRoot sectorRoot = darkzoneTransform.GetComponent<ZoneSectorRoot>() ?? darkzoneTransform.gameObject.AddComponent<ZoneSectorRoot>();
        ZoneData zone01 = AssetDatabase.LoadAssetAtPath<ZoneData>(Zone01AssetPath);
        if (zone01 != null)
            sectorRoot.ZoneData = zone01;

        Sprite crateSprite = LoadBestSprite(CrateSpritePath);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate", CratePrefabPath), new Vector3(-6.0f, 38.8f, 0f), crateSprite, 5);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate (1)", CratePrefabPath), new Vector3(7.5f, 39.2f, 0f), crateSprite, 15);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate (2)", CratePrefabPath), new Vector3(19.2f, 25.8f, 0f), crateSprite, 25);
        ConfigureCrate(GetOrInstantiateChild(darkzoneTransform, "Crate (3)", CratePrefabPath), new Vector3(-7.5f, 18.8f, 0f), crateSprite, 35);

        ConfigureSpawner(GetOrInstantiateChild(darkzoneTransform, "EnemySpawn", EnemySpawnPrefabPath), new Vector3(8.5f, 30.8f, 0f), 12f);
        ConfigureSpawner(GetOrInstantiateChild(darkzoneTransform, "EnemySpawn_Outpost", EnemySpawnPrefabPath), new Vector3(5.0f, 24.0f, 0f), 12f);
        ConfigureSpawner(GetOrInstantiateChild(darkzoneTransform, "EnemySpawn_Evac", EnemySpawnPrefabPath), new Vector3(28.0f, 30.8f, 0f), 11f);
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
