using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class SetupEnemyAnimations
{
    private const string AnimDir = "Assets/Animations/Enemy";
    private const string SpriteSheetPath = "Assets/Sprites/GZ2-Zombie-Cop.png";
    private const string PrefabPath = "Assets/Prefabs/CommonEnemy.prefab";

    [MenuItem("Darkzone/Setup Enemy Animations")]
    public static void Execute()
    {
        if (!Directory.Exists(AnimDir))
        {
            Directory.CreateDirectory(AnimDir);
            AssetDatabase.Refresh();
        }

        Dictionary<string, Sprite> spriteMap = LoadSpriteMap();
        if (spriteMap == null || !ValidateRequiredSprites(spriteMap))
            return;

        AnimationClip runClip = CreateOrUpdateSpriteClip(
            AnimDir + "/Enemy_Run.anim", "Enemy_Run", spriteMap, 0, 6, 10f, true);
        AnimationClip attackClip = CreateOrUpdateSpriteClip(
            AnimDir + "/Enemy_Attack.anim", "Enemy_Attack", spriteMap, 7, 13, 14f, false);
        AnimationClip deathClip = CreateOrUpdateSpriteClip(
            AnimDir + "/Enemy_Death.anim", "Enemy_Death", spriteMap, 18, 28, 12f, false);

        if (runClip == null || attackClip == null || deathClip == null)
            return;

        AnimatorController controller = BuildController(runClip, attackClip, deathClip);
        UpdateCommonEnemyPrefab(controller, spriteMap["GZ2-Zombie-Cop_0"]);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Darkzone] Enemy animations setup complete!");
    }

    private static Dictionary<string, Sprite> LoadSpriteMap()
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(SpriteSheetPath);
        if (assets == null || assets.Length == 0)
        {
            Debug.LogError($"[Darkzone] Could not load sprites from '{SpriteSheetPath}'.");
            return null;
        }

        var spriteMap = new Dictionary<string, Sprite>();
        foreach (Object obj in assets)
        {
            if (obj is Sprite sprite)
                spriteMap[sprite.name] = sprite;
        }
        return spriteMap;
    }

    private static bool ValidateRequiredSprites(Dictionary<string, Sprite> spriteMap)
    {
        bool allFound = true;
        allFound &= CheckRange(spriteMap, 0, 6);
        allFound &= CheckRange(spriteMap, 7, 13);
        allFound &= CheckRange(spriteMap, 18, 28);
        return allFound;
    }

    private static bool CheckRange(Dictionary<string, Sprite> spriteMap, int startIdx, int endIdx)
    {
        for (int i = startIdx; i <= endIdx; i++)
        {
            string key = $"GZ2-Zombie-Cop_{i}";
            if (!spriteMap.ContainsKey(key))
            {
                Debug.LogError($"[Darkzone] Missing sprite '{key}' in '{SpriteSheetPath}'.");
                return false;
            }
        }
        return true;
    }

    private static AnimationClip CreateOrUpdateSpriteClip(
        string clipPath,
        string clipName,
        Dictionary<string, Sprite> spriteMap,
        int startIdx,
        int endIdx,
        float frameRate,
        bool loop)
    {
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        bool isNew = clip == null;
        if (isNew)
        {
            clip = new AnimationClip { name = clipName };
        }
        else
        {
            clip.ClearCurves();
            clip.name = clipName;
        }

        clip.frameRate = frameRate;

        int frameCount = endIdx - startIdx + 1;
        ObjectReferenceKeyframe[] keyframes = new ObjectReferenceKeyframe[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            string key = $"GZ2-Zombie-Cop_{startIdx + i}";
            keyframes[i] = new ObjectReferenceKeyframe
            {
                time = i / frameRate,
                value = spriteMap[key]
            };
        }

        EditorCurveBinding binding = new EditorCurveBinding
        {
            type = typeof(SpriteRenderer),
            path = "",
            propertyName = "m_Sprite"
        };
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        settings.stopTime = frameCount / frameRate;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        if (isNew)
            AssetDatabase.CreateAsset(clip, clipPath);
        else
            EditorUtility.SetDirty(clip);

        return clip;
    }

    private static AnimatorController BuildController(
        AnimationClip runClip,
        AnimationClip attackClip,
        AnimationClip deathClip)
    {
        string controllerPath = AnimDir + "/EnemyController.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        EnsureParam(controller, "IsAttacking", AnimatorControllerParameterType.Bool, false, 0f);
        EnsureParam(controller, "IsDead", AnimatorControllerParameterType.Bool, false, 0f);
        EnsureParam(controller, "RunSpeed", AnimatorControllerParameterType.Float, false, 1f);
        EnsureParam(controller, "AttackSpeed", AnimatorControllerParameterType.Float, false, 1f);

        AnimatorStateMachine rootStateMachine = controller.layers[0].stateMachine;

        foreach (ChildAnimatorState childState in rootStateMachine.states)
        {
            rootStateMachine.RemoveState(childState.state);
        }

        foreach (AnimatorStateTransition t in rootStateMachine.anyStateTransitions)
        {
            rootStateMachine.RemoveAnyStateTransition(t);
        }

        AnimatorState runState = rootStateMachine.AddState("Run", new Vector3(250, 0, 0));
        runState.motion = runClip;
        runState.speed = 1f;
        runState.speedParameterActive = true;
        runState.speedParameter = "RunSpeed";

        AnimatorState attackState = rootStateMachine.AddState("Attack", new Vector3(500, 0, 0));
        attackState.motion = attackClip;
        attackState.speed = 1f;
        attackState.speedParameterActive = true;
        attackState.speedParameter = "AttackSpeed";

        AnimatorState deathState = rootStateMachine.AddState("Death", new Vector3(250, 140, 0));
        deathState.motion = deathClip;
        deathState.speed = 1f;

        rootStateMachine.defaultState = runState;

        AnimatorStateTransition runToAttack = runState.AddTransition(attackState);
        runToAttack.AddCondition(AnimatorConditionMode.If, 0f, "IsAttacking");
        runToAttack.hasExitTime = false;
        runToAttack.duration = 0f;

        AnimatorStateTransition attackToRun = attackState.AddTransition(runState);
        attackToRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsAttacking");
        attackToRun.hasExitTime = false;
        attackToRun.duration = 0f;

        AnimatorStateTransition anyToDeath = rootStateMachine.AddAnyStateTransition(deathState);
        anyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "IsDead");
        anyToDeath.hasExitTime = false;
        anyToDeath.duration = 0f;
        anyToDeath.canTransitionToSelf = false;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static void EnsureParam(
        AnimatorController controller,
        string paramName,
        AnimatorControllerParameterType type,
        bool defaultBool,
        float defaultFloat)
    {
        for (int i = 0; i < controller.parameters.Length; i++)
        {
            if (controller.parameters[i].name == paramName)
            {
                if (controller.parameters[i].type == type)
                {
                    var existing = controller.parameters;
                    existing[i].defaultBool = defaultBool;
                    existing[i].defaultFloat = defaultFloat;
                    controller.parameters = existing;
                    return;
                }
                controller.RemoveParameter(i);
                break;
            }
        }

        controller.AddParameter(new AnimatorControllerParameter
        {
            name = paramName,
            type = type,
            defaultBool = defaultBool,
            defaultFloat = defaultFloat
        });
    }

    private static void UpdateCommonEnemyPrefab(AnimatorController controller, Sprite defaultSprite)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null)
        {
            Debug.LogError($"[Darkzone] Could not load prefab at '{PrefabPath}'.");
            return;
        }

        try
        {
            root.transform.localScale = new Vector3(1.17f, 1.17f, 1f);

            SpriteRenderer sr = root.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sprite = defaultSprite;
                sr.color = Color.white;
                sr.sortingOrder = 9;
                if (sr.sharedMaterial == null)
                {
                    string matPath = AssetDatabase.GUIDToAssetPath("a97c105638bdf8b4a8650670310a4cd3");
                    if (!string.IsNullOrEmpty(matPath))
                        sr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                }
            }

            BoxCollider2D rootCol = root.GetComponent<BoxCollider2D>();
            if (rootCol != null)
            {
                Object.DestroyImmediate(rootCol);
            }

            SetupChildHitbox(root, sr);

            Transform healthBarTransform = root.transform.Find("HealthBarCanvas");
            if (healthBarTransform != null)
            {
                RectTransform rt = healthBarTransform.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.localScale = Vector3.one;
                    rt.sizeDelta = new Vector2(0.8f, 0.085f);
                    rt.anchoredPosition = new Vector2(0f, 0.6f);
                }

                Canvas canvas = healthBarTransform.GetComponent<Canvas>();
                if (canvas != null)
                {
                    canvas.sortingOrder = 15;
                }
            }

            Animator animator = root.GetComponent<Animator>();
            if (animator == null)
                animator = root.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;

            EnemyAnimation enemyAnim = root.GetComponent<EnemyAnimation>();
            if (enemyAnim == null)
                enemyAnim = root.AddComponent<EnemyAnimation>();

            SerializedObject so = new SerializedObject(enemyAnim);
            so.FindProperty("animator").objectReferenceValue = animator;
            so.FindProperty("spriteRenderer").objectReferenceValue = sr;
            so.FindProperty("enemy").objectReferenceValue = root.GetComponent<Enemy>();
            so.FindProperty("enemyMovement").objectReferenceValue = root.GetComponent<EnemyMovement>();
            so.FindProperty("enemyAttack").objectReferenceValue = root.GetComponent<EnemyAttack>();
            so.FindProperty("rb").objectReferenceValue = root.GetComponent<Rigidbody2D>();
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void SetupChildHitbox(GameObject root, SpriteRenderer ownerSr)
    {
        Transform hitboxTransform = root.transform.Find("Hitbox");
        bool isNewHitbox = hitboxTransform == null;

        if (isNewHitbox)
        {
            GameObject hitboxObj = new GameObject("Hitbox");
            hitboxObj.transform.SetParent(root.transform, false);
            hitboxObj.transform.localPosition = Vector3.zero;
            hitboxObj.transform.localRotation = Quaternion.identity;
            hitboxObj.transform.localScale = Vector3.one;
            hitboxObj.layer = root.layer;
            hitboxTransform = hitboxObj.transform;
        }
        else
        {
            hitboxTransform.gameObject.layer = root.layer;
        }

        BoxCollider2D hitboxCollider = hitboxTransform.GetComponent<BoxCollider2D>();
        if (hitboxCollider == null)
            hitboxCollider = hitboxTransform.gameObject.AddComponent<BoxCollider2D>();
        hitboxCollider.isTrigger = false;

        EnemyHitbox enemyHitbox = hitboxTransform.GetComponent<EnemyHitbox>();
        bool isNewComponent = enemyHitbox == null;
        if (isNewComponent)
            enemyHitbox = hitboxTransform.gameObject.AddComponent<EnemyHitbox>();

        SerializedObject hitboxSo = new SerializedObject(enemyHitbox);
        hitboxSo.FindProperty("targetEnemy").objectReferenceValue = root.GetComponent<Enemy>();
        hitboxSo.FindProperty("ownerSpriteRenderer").objectReferenceValue = ownerSr;
        if (isNewHitbox || isNewComponent)
        {
            hitboxSo.FindProperty("hitboxSize").vector2Value = new Vector2(0.55f, 0.7f);
            hitboxSo.FindProperty("hitboxOffset").vector2Value = Vector2.zero;
        }
        hitboxSo.ApplyModifiedPropertiesWithoutUndo();

        enemyHitbox.ApplyHitboxSettings();
    }
}
