using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Builds the Stage 2 Subway Darkzone arena inside Zone_02 using
/// MapGrid_Template (0.5 cellSize), Assets/Tiles tilesets, and Subway prop prefabs.
/// </summary>
public static class SubwayMapBuilder
{
    private const string MapTemplatePath = "Assets/Tiles/MapGrid_Template.prefab";
    private const string TilesRoot = "Assets/Tiles";
    private const string SubwayPrefabsRoot = "Assets/Prefabs/Subway";
    private const string Zone02AssetPath = "Assets/Zones/Zone_02.asset";
    private const string CratePrefabPath = "Assets/Prefabs/Crate.prefab";
    private const string EnemySpawnPrefabPath = "Assets/Prefabs/EnemySpawn.prefab";
    private const string CommonEnemyPrefabPath = "Assets/Prefabs/CommonEnemy.prefab";
    private const string CrateSpritePath = "Assets/ModernExteriors/ME_Theme_Sorter_32x32/23_MIlitary_Base_Singles_32x32/23_MIlitary_Base_32x32_Military_Tent_Box_Closed.png";

    // Local 0.5-unit grid coordinates around Zone_02 at (120, 0, 0) -> 22 x 13 world units (X = 109..131, Y = -6..+7)
    private const int FenceXMin = -22;
    private const int FenceXMax = 21;
    private const int FenceYMin = -12;
    private const int FenceYMax = 13;

    [MenuItem("Tools/Darkzone/Build Subway Map")]
    public static void BuildMap()
    {
        GameObject zone2 = FindZone02Root();
        if (zone2 == null)
        {
            Debug.LogError("[SubwayMapBuilder] Could not find 'Zone_02' root GameObject in the active scene.");
            return;
        }

        GameObject templatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapTemplatePath);
        if (templatePrefab == null)
        {
            Debug.LogError($"[SubwayMapBuilder] Missing map grid template at '{MapTemplatePath}'.");
            return;
        }

        ZoneSectorRoot sectorRoot = zone2.GetComponent<ZoneSectorRoot>() ?? zone2.AddComponent<ZoneSectorRoot>();
        ZoneData zone02 = AssetDatabase.LoadAssetAtPath<ZoneData>(Zone02AssetPath);
        if (zone02 != null)
            sectorRoot.ZoneData = zone02;

        // Remove previous generated Map for idempotency
        Transform existingMap = zone2.transform.Find("Map");
        if (existingMap != null)
            Object.DestroyImmediate(existingMap.gameObject);

        // Instantiate 0.5x0.5 MapGrid_Template at Zone_02 local origin (world 120, 0, 0)
        GameObject mapRoot = (GameObject)PrefabUtility.InstantiatePrefab(templatePrefab, zone2.transform);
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
        PaintPlatformEdge(pavementTilemap);
        PaintDetails(detailTilemap);
        PaintBordersAndColliders(borderTilemap, collidersRoot);
        PlaceSubwayProps(propsRoot);
        UpdateGameplayObjects(zone2.transform);

        Physics2D.SyncTransforms();
        EditorUtility.SetDirty(zone2);
        EditorSceneManager.MarkSceneDirty(zone2.scene);
        Debug.Log("[SubwayMapBuilder] Successfully built 'Subway' arena inside Zone_02.");
    }

    private static GameObject FindZone02Root()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        foreach (GameObject root in activeScene.GetRootGameObjects())
        {
            if (root.name == "Zone_02")
                return root;
        }
        return GameObject.Find("Zone_02");
    }

    private static Tilemap GetRequiredTilemap(Transform mapRoot, string childName)
    {
        Transform child = mapRoot.Find(childName);
        Tilemap tm = child != null ? child.GetComponent<Tilemap>() : null;
        if (tm == null)
            Debug.LogError($"[SubwayMapBuilder] Missing Tilemap '{childName}' in MapGrid_Template.");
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
            Debug.LogError($"[SubwayMapBuilder] Missing tile asset at '{path}'.");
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
        string path = $"{SubwayPrefabsRoot}/{prefabName}.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError($"[SubwayMapBuilder] Missing Subway prefab at '{path}'.");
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
        Tile trackClean = LoadTile("Grounds", "Ground_Asphalt_Clean");
        Tile trackGravel = LoadTile("Grounds", "Ground_Gravel");
        Tile[] trackVars = new Tile[8];
        for (int i = 0; i < 8; i++)
            trackVars[i] = LoadTile("Grounds", $"Ground_Asphalt_Var{i + 1}");

        Tile[] whiteFloors = new Tile[8];
        for (int i = 0; i < 8; i++)
            whiteFloors[i] = LoadTile("Subway", $"Subway_Floor_White_{i + 1}");
        Tile whiteGrid = LoadTile("Subway", "Subway_Floor_White_Grid");

        // South Track Trench (strictly inside outer perimeter walls: gx = -21..20, gy = -11..-5)
        for (int gx = FenceXMin + 1; gx <= FenceXMax - 1; gx++)
        {
            for (int gy = FenceYMin + 1; gy <= -5; gy++)
            {
                int h = CellHash(gx, gy, 12);
                Tile chosen = h < 3 ? trackClean : (h == 11 ? trackGravel : trackVars[h - 3]);
                groundTm.SetTile(new Vector3Int(gx, gy, 0), chosen);
            }
        }

        // North Station Platform & Concourse Floor (strictly inside perimeter walls: gx = -21..20, gy = -4..12)
        for (int gx = FenceXMin + 1; gx <= FenceXMax - 1; gx++)
        {
            for (int gy = -4; gy <= FenceYMax - 1; gy++)
            {
                bool inWestFoyer = gx >= -21 && gx <= -11 && gy >= 6 && gy <= 12;
                bool inEastEvacAlcove = gx >= 11 && gx <= 20 && gy >= 6 && gy <= 12;

                Tile floorTile = (inWestFoyer || inEastEvacAlcove)
                    ? whiteGrid
                    : whiteFloors[CellHash(gx, gy, whiteFloors.Length)];

                groundTm.SetTile(new Vector3Int(gx, gy, 0), floorTile);
            }
        }
    }

    private static void PaintPlatformEdge(Tilemap pavementTm)
    {
        Tile edgeSW = LoadTile("Subway", "Subway_PlatformEdge_SW");
        Tile edgeS = LoadTile("Subway", "Subway_PlatformEdge_S");
        Tile edgeSE = LoadTile("Subway", "Subway_PlatformEdge_SE");

        pavementTm.SetTile(new Vector3Int(-21, -4, 0), edgeSW);
        for (int gx = -20; gx <= 19; gx++)
            pavementTm.SetTile(new Vector3Int(gx, -4, 0), edgeS);
        pavementTm.SetTile(new Vector3Int(20, -4, 0), edgeSE);
    }

    private static void PaintDetails(Tilemap detailTm)
    {
        Tile tactileH = LoadTile("Subway", "Subway_Tactile_H");
        Tile tactileV = LoadTile("Subway", "Subway_Tactile_V");
        Tile railH = LoadTile("Subway", "Subway_Rail_H");

        // Horizontal yellow tactile safety strip above platform edge
        for (int gx = -20; gx <= 19; gx++)
            detailTm.SetTile(new Vector3Int(gx, -3, 0), tactileH);

        // Vertical tactile guidance paths (to entrance stairs & NE ServiceDoor evac)
        for (int gy = 3; gy <= 7; gy++)
            detailTm.SetTile(new Vector3Int(-5, gy, 0), tactileV);

        for (int gy = -2; gy <= 8; gy++)
            detailTm.SetTile(new Vector3Int(17, gy, 0), tactileV);

        // Train rails in sunken trench
        for (int gx = -21; gx <= 20; gx++)
            detailTm.SetTile(new Vector3Int(gx, -8, 0), railH);
    }

    private static void PaintBordersAndColliders(Tilemap borderTm, Transform collidersRoot)
    {
        Tile wallNW = LoadTile("Borders", "Border_ConcreteWall_NW");
        Tile wallN = LoadTile("Borders", "Border_ConcreteWall_N");
        Tile wallNE = LoadTile("Borders", "Border_ConcreteWall_NE");
        Tile wallW = LoadTile("Borders", "Border_ConcreteWall_W");
        Tile wallE = LoadTile("Borders", "Border_ConcreteWall_E");
        Tile wallSW = LoadTile("Borders", "Border_ConcreteWall_SW");
        Tile wallS = LoadTile("Borders", "Border_ConcreteWall_S");
        Tile wallSE = LoadTile("Borders", "Border_ConcreteWall_SE");

        borderTm.SetTile(new Vector3Int(FenceXMin, FenceYMax, 0), wallNW);
        borderTm.SetTile(new Vector3Int(FenceXMax, FenceYMax, 0), wallNE);
        borderTm.SetTile(new Vector3Int(FenceXMin, FenceYMin, 0), wallSW);
        borderTm.SetTile(new Vector3Int(FenceXMax, FenceYMin, 0), wallSE);

        for (int gx = FenceXMin + 1; gx < FenceXMax; gx++)
        {
            borderTm.SetTile(new Vector3Int(gx, FenceYMax, 0), wallN);
            borderTm.SetTile(new Vector3Int(gx, FenceYMin, 0), wallS);
        }

        for (int gy = FenceYMin + 1; gy < FenceYMax; gy++)
        {
            borderTm.SetTile(new Vector3Int(FenceXMin, gy, 0), wallW);
            borderTm.SetTile(new Vector3Int(FenceXMax, gy, 0), wallE);
        }

        TilemapCollider2D tmc = borderTm.GetComponent<TilemapCollider2D>();
        if (tmc != null) tmc.ProcessTilemapChanges();
        CompositeCollider2D cc = borderTm.GetComponent<CompositeCollider2D>();
        if (cc != null) cc.GenerateGeometry();

        // Leak-proof outer walls + platform-edge safety barrier
        CreatePerimeterColliderBox(collidersRoot, "WallCollider_North", new Vector2(120.0f, 6.75f), new Vector2(22.5f, 0.50f));
        CreatePerimeterColliderBox(collidersRoot, "WallCollider_South", new Vector2(120.0f, -5.75f), new Vector2(22.5f, 0.50f));
        CreatePerimeterColliderBox(collidersRoot, "WallCollider_West", new Vector2(109.25f, 0.50f), new Vector2(0.50f, 13.5f));
        CreatePerimeterColliderBox(collidersRoot, "WallCollider_East", new Vector2(130.75f, 0.50f), new Vector2(0.50f, 13.5f));
        CreatePerimeterColliderBox(collidersRoot, "PlatformEdgeCollider", new Vector2(120.0f, -2.15f), new Vector2(21.5f, 0.30f));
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

    // ── Subway Prop Placement ────────────────────────────────────────────

    private static void PlaceSubwayProps(Transform propsRoot)
    {
        // Track Trench
        SpawnProp(propsRoot, "Subway_Train", "Train_Center", new Vector2(120.0f, -3.7f));
        SpawnProp(propsRoot, "Subway_TunnelArch", "TunnelArch_West", new Vector2(111.5f, -3.5f));
        SpawnProp(propsRoot, "Subway_TunnelArch", "TunnelArch_East", new Vector2(128.5f, -3.5f));

        // North Wall & Maintenance Evac Alcove
        SpawnProp(propsRoot, "Subway_TicketTerminal", "TicketTerminal_NW", new Vector2(111.0f, 5.7f));
        SpawnProp(propsRoot, "Subway_EntranceStairs", "EntranceStairs_North", new Vector2(117.5f, 5.1f));
        SpawnProp(propsRoot, "Subway_MapMonitor", "MapMonitor_North", new Vector2(120.2f, 5.7f));
        SpawnProp(propsRoot, "Subway_Elevator", "Elevator_North", new Vector2(122.8f, 5.5f));
        SpawnProp(propsRoot, "Subway_DepartureBoard", "DepartureBoard_NE", new Vector2(124.8f, 5.7f));
        SpawnProp(propsRoot, "Subway_ControlBox", "ControlBox_Evac", new Vector2(126.7f, 5.7f));
        SpawnProp(propsRoot, "Subway_ServiceDoor", "Evac_ServiceDoor", new Vector2(128.5f, 5.7f));
        SpawnProp(propsRoot, "Subway_EmergencyBox", "EmergencyBox_Evac", new Vector2(129.6f, 5.8f));

        // NW Foyer & Turnstiles
        SpawnProp(propsRoot, "Subway_VendingMachine", "VendingMachine_West", new Vector2(110.3f, 4.3f));
        SpawnProp(propsRoot, "Subway_CoffeeMachine", "CoffeeMachine_West", new Vector2(110.3f, 3.0f));
        SpawnProp(propsRoot, "Subway_Turnstile", "Turnstile_1", new Vector2(112.5f, 3.2f));
        SpawnProp(propsRoot, "Subway_Turnstile", "Turnstile_2", new Vector2(113.2f, 3.2f));
        SpawnProp(propsRoot, "Subway_Turnstile", "Turnstile_3", new Vector2(113.9f, 3.2f));

        // Platform Pillars, Seating, Railings & Atmospheric Props
        SpawnProp(propsRoot, "Subway_Pillar", "Pillar_West", new Vector2(115.8f, 2.4f));
        SpawnProp(propsRoot, "Subway_Pillar", "Pillar_Center", new Vector2(120.8f, 2.4f));
        SpawnProp(propsRoot, "Subway_Pillar", "Pillar_East", new Vector2(125.6f, 2.4f));

        SpawnProp(propsRoot, "Subway_Bench", "Bench_West", new Vector2(112.8f, 0.8f));
        SpawnProp(propsRoot, "Subway_Bench", "Bench_East", new Vector2(124.2f, 0.8f));
        SpawnProp(propsRoot, "Subway_StationSeats", "StationSeats_Center", new Vector2(118.4f, 0.7f));

        SpawnProp(propsRoot, "Subway_Railing", "Railing_West", new Vector2(111.5f, -1.6f));
        SpawnProp(propsRoot, "Subway_Railing", "Railing_East", new Vector2(128.5f, -1.6f));

        SpawnProp(propsRoot, "Subway_Locker", "Locker_East_1", new Vector2(129.7f, 2.8f));
        SpawnProp(propsRoot, "Subway_Locker", "Locker_East_2", new Vector2(129.7f, 1.4f));

        SpawnProp(propsRoot, "Subway_SurvivorMattress", "SurvivorMattress_SW", new Vector2(110.5f, 0.2f));
        SpawnProp(propsRoot, "Subway_Suitcase", "Suitcase_Platform", new Vector2(116.8f, 1.0f));
        SpawnProp(propsRoot, "Subway_Suitcase", "Suitcase_East", new Vector2(128.6f, 1.8f));
        SpawnProp(propsRoot, "Subway_TrashBag", "TrashBag_West", new Vector2(110.6f, 1.4f));
        SpawnProp(propsRoot, "Subway_TrashBag", "TrashBag_East", new Vector2(126.4f, 3.4f));
    }

    // ── Gameplay Objects Wiring & Placement ──────────────────────────────

    private static void UpdateGameplayObjects(Transform zone2Transform)
    {
        // SpawnPoint in NW foyer entry
        Transform spawnPoint = zone2Transform.Find("SpawnPoint");
        if (spawnPoint != null)
            spawnPoint.position = new Vector3(111.5f, 1.8f, 0f);
        else
            Debug.LogWarning("[SubwayMapBuilder] Could not find 'Zone_02/SpawnPoint'.");

        // ExitTeleporter trigger flush in front of Evac_ServiceDoor
        Transform exitTeleporter = zone2Transform.Find("ExitTeleporter");
        if (exitTeleporter != null)
        {
            exitTeleporter.position = new Vector3(128.5f, 4.7f, 0f);
            BoxCollider2D col = exitTeleporter.GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                col.offset = Vector2.zero;
                col.size = new Vector2(2.2f, 1.8f);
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
            Debug.LogWarning("[SubwayMapBuilder] Could not find 'Zone_02/ExitTeleporter'.");
        }

        // Remove any existing extra crates so strictly 3 remain
        var toRemove = new List<GameObject>();
        foreach (Transform ch in zone2Transform)
        {
            if (ch.name.StartsWith("Crate") && ch.name != "Crate" && ch.name != "Crate (1)" && ch.name != "Crate (2)")
                toRemove.Add(ch.gameObject);
        }
        foreach (GameObject go in toRemove)
            Object.DestroyImmediate(go);

        // Exactly 3 Crates (Waves 5, 15, 25)
        Sprite crateSprite = LoadBestSprite(CrateSpritePath);
        ConfigureCrate(GetOrInstantiateChild(zone2Transform, "Crate", CratePrefabPath), new Vector3(113.4f, 5.2f, 0f), crateSprite, 5);
        ConfigureCrate(GetOrInstantiateChild(zone2Transform, "Crate (1)", CratePrefabPath), new Vector3(118.4f, -0.6f, 0f), crateSprite, 15);
        ConfigureCrate(GetOrInstantiateChild(zone2Transform, "Crate (2)", CratePrefabPath), new Vector3(128.4f, 0.3f, 0f), crateSprite, 25);

        // 3 EnemySpawners wired with CommonEnemy.prefab
        GameObject commonEnemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CommonEnemyPrefabPath);
        ConfigureSpawner(GetOrInstantiateChild(zone2Transform, "EnemySpawn_West", EnemySpawnPrefabPath), new Vector3(112.0f, -0.5f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone2Transform, "EnemySpawn_Center", EnemySpawnPrefabPath), new Vector3(120.5f, 3.8f, 0f), 12f, commonEnemyPrefab);
        ConfigureSpawner(GetOrInstantiateChild(zone2Transform, "EnemySpawn_East", EnemySpawnPrefabPath), new Vector3(127.4f, 2.6f, 0f), 12f, commonEnemyPrefab);
    }

    private static GameObject GetOrInstantiateChild(Transform parent, string childName, string prefabPath)
    {
        Transform existing = parent.Find(childName);
        if (existing != null)
            return existing.gameObject;

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[SubwayMapBuilder] Prefab not found at '{prefabPath}' for '{childName}'.");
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
