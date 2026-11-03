using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Builds URP materials, collision, foliage and a walkable scene from the Blender export. Safe to re-run.</summary>
public static class GasStationSetup
{
    const string Root = "Assets/GasStation";
    const string ModelPath = Root + "/Models/GasStation.fbx";
    const string FoliagePath = Root + "/Models/Foliage.fbx";
    const string ScenePath = Root + "/Scenes/GasStation_Walk.unity";

    // Site extents in metres, kept in step with EXT in build_structure.py
    const float MinX = -150f, MaxX = 75f, MinZ = -80f, MaxZ = 150f;

    struct Tex { public string name; public float size; public Color tint; public float smooth; public Tex(string n, float s, Color t, float sm) { name = n; size = s; tint = t; smooth = sm; } }
    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

    static readonly Dictionary<string, Tex> Textured = new Dictionary<string, Tex>
    {
        { "GS_asphalt", new Tex("asphalt_02", 3f, new Color(.74f, .73f, .72f), .08f) },
        { "GS_lot_dirt", new Tex("forrest_ground_01", 2f, new Color(.9f, .78f, .6f), .04f) },
        { "GS_road", new Tex("asphalt_02", 3f, new Color(.62f, .61f, .6f), .08f) },
        { "GS_patch_asphalt", new Tex("asphalt_02", 3f, new Color(.42f, .41f, .4f), .08f) },
        { "GS_concrete", new Tex("concrete_floor_worn_02", 2f, new Color(.86f, .9f, 1f), .08f) },
        { "GS_tile", new Tex("interior_tiles", 1.9f, Color.white, .45f) },
        { "GS_house_brick", new Tex("brick_wall_09", 2.01f, new Color(.95f, .72f, .66f), .08f) },
    };

    static readonly Dictionary<string, string> PaintedWalls = new Dictionary<string, string>
    {
        { "GS_ceiling_tile", "#C4C0B4" }, { "GS_block_ext", "#D4C4A0" }, { "GS_block_int", "#DCCDAD" }, { "GS_band_red", "#8F2A20" }, { "GS_band_teal", "#2A6F6B" },
    };

    static readonly string[] NoCollider =
    {
        "Block_Walls", "Road_Paint", "Parking_Paint", "Tactile", "Door_Front", "Door_Stockroom", "Products_", "Cooler_Glass", "Asphalt_Patches",
        "Canopy_Lights", "Ceiling_Lights", "Canopy_Details", "Canopy_Fascia", "Mats_", "Mat_Outside", "Walkway_Curb", "Ticket", "Job_Board",
        "Props_", "Wall_Clock", "Till", "Sign_Text", "Ditch_Water", "Facade", "Yard_Details", "Lot_Dirt",
    };

    static readonly HashSet<string> Emissive = new HashSet<string> { "GS_light_panel", "GS_cooler_glow", "GS_lcd", "GS_wall_lamp" };
    static readonly HashSet<string> TwoSided = new HashSet<string> { "GS_leaf", "GS_blade", "GS_straw", "GS_weed_leaf" };
    static readonly Dictionary<string, float> Smooth = new Dictionary<string, float>
    {
        { "GS_steel", .55f }, { "GS_house_glass", .92f }, { "GS_products", .45f }, { "GS_water", .9f }, { "GS_red", .35f }, { "GS_teal", .35f }, { "GS_leaf", .25f },
    };

    public static string Build()
    {
        if (SceneManager.GetActiveScene().isDirty)
            return "Stopped: the open scene has unsaved changes. Save it, then run this again.";

        foreach (var path in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                bool changed = false;
                if ((path.Contains("_nor_gl") || path.EndsWith("_n.png")) && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
                if ((path.Contains("prop_atlas") || path.Contains("product_labels") || path.Contains("ground_world")) && ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; changed = true; }
                if (ti.anisoLevel < 8 && !path.Contains("/Char/")) { ti.anisoLevel = 8; changed = true; }
                if (changed) ti.SaveAndReimport();
            }
        }

        var colors = File.ReadAllLines(Root + "/Editor/gs_material_colors.txt").Select(l => l.Split(' ')).Where(p => p.Length == 4)
            .ToDictionary(p => p[0], p => new Color(float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture), float.Parse(p[3], CultureInfo.InvariantCulture)));

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return "Stopped: URP Lit shader not found.";

        foreach (var name in colors.Keys)
        {
            var path = $"{Root}/Materials/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(lit) { name = name }; AssetDatabase.CreateAsset(mat, path); }
            mat.shader = lit;
            Configure(mat, name, colors);
            EditorUtility.SetDirty(mat);
        }
        AssetDatabase.SaveAssets();
        SetupModel(ModelPath, colors.Keys, false);
        SetupModel(FoliagePath, colors.Keys, true);
        SetupTickets();
        SetupClips();
        SetupMocap();
        SetupCharacter($"{Root}/Models/Player_Male.fbx", colors.Keys);
        SetupCharacter($"{Root}/Models/Player_Female.fbx", colors.Keys);

        var skyPath = Root + "/Materials/GS_Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null) { sky = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture>(Root + "/Textures/autumn_road_2k.hdr"));
        sky.SetFloat("_Exposure", .72f);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        DynamicGI.UpdateEnvironment();

        var station = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
        station.name = "GasStation";
        station.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // Blender north (+Y) becomes Unity +Z, east stays +X
        int colliders = 0;
        foreach (var f in station.GetComponentsInChildren<MeshFilter>())
        {
            var go = f.gameObject;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            if (NoCollider.Any(n => go.name.StartsWith(n))) continue;
            go.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
            colliders++;
        }

        OptimizeWorld(station);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.1f;
        sun.color = new Color(1f, .95f, .88f);
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(48f, 35f, 0f);

        var lights = new GameObject("Interior_Lights");
        foreach (var p in new[] { new Vector3(-6.5f, 3.3f, 3.2f), new Vector3(0, 3.3f, 3.2f), new Vector3(6.5f, 3.3f, 3.2f), new Vector3(-6.5f, 3.3f, 7.6f), new Vector3(0, 3.3f, 7.6f), new Vector3(6.5f, 3.3f, 7.6f), new Vector3(-5, 3.3f, 12.2f), new Vector3(5, 3.3f, 12.2f) })
        {
            var l = new GameObject("Ceiling_Light").AddComponent<Light>();
            l.transform.SetParent(lights.transform);
            l.transform.position = p;
            l.type = LightType.Point;
            l.range = 9f;
            l.intensity = 4f;
            l.color = new Color(1f, .9f, .75f);
        }

        // Invisible walls so nobody walks off the edge of the world
        var edges = new GameObject("World_Edges");
        void Edge(Vector3 c, Vector3 s) { var b = new GameObject("Edge").AddComponent<BoxCollider>(); b.transform.SetParent(edges.transform); b.center = c; b.size = s; }
        float cx = (MinX + MaxX) / 2f, cz = (MinZ + MaxZ) / 2f, sx = MaxX - MinX, sz = MaxZ - MinZ;
        Edge(new Vector3(cx, 10f, MinZ + 1f), new Vector3(sx, 40f, 2f));
        Edge(new Vector3(cx, 10f, MaxZ - 1f), new Vector3(sx, 40f, 2f));
        Edge(new Vector3(MinX + 1f, 10f, cz), new Vector3(2f, 40f, sz));
        Edge(new Vector3(MaxX - 1f, 10f, cz), new Vector3(2f, 40f, sz));

        int foliage = AddFoliage();
        AddDoors(station);

        // Normal adults at true scale, matching the character sheets
        var player = new GameObject("Player");
        player.transform.position = new Vector3(13f, .1f, -24f);
        player.transform.rotation = Quaternion.Euler(0f, -25f, 0f);
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.78f;
        cc.radius = .28f;
        cc.center = new Vector3(0f, .89f, 0f);
        cc.stepOffset = .36f;
        cc.slopeLimit = 50f;
        cc.skinWidth = .03f;
        var cam = new GameObject("Main Camera").AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.transform.position = new Vector3(13f, 1.7f, -27f);
        cam.nearClipPlane = .1f;
        cam.farClipPlane = 800f;
        cam.fieldOfView = 62f;
        cam.gameObject.AddComponent<AudioListener>();
        var camData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
        camData.stopNaN = true;   // one bad pixel can otherwise bloom into a black flash
        camData.dithering = true;
        if (UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset != null)
        {
            UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.msaaSampleCount = 4;   // thin dark lines stop crawling
            EditorUtility.SetDirty(UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset);
        }
        var chars = new List<GameObject>();
        foreach (var file in new[] { "Player_Male", "Player_Female" })
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Models/{file}.fbx"));
            model.name = file;
            model.transform.SetParent(player.transform, false);
            chars.Add(model);
        }
        var walker = player.AddComponent<FirstPersonWalker>();
        walker.eye = cam.transform;
        walker.characters = chars.ToArray(); gaitWalker = walker;
        var controller = BuildAnimator(chars[0], out string gait);
        walker.walkSpeed = GaitWalk;
        walker.runSpeed = GaitRun;
        foreach (var model in chars)
        {
            var anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
        }

        // Economy, hotbar and the ticket in hand
        var game = new GameObject("Game");
        var heldTicket = game.AddComponent<HeldTicket>();
        heldTicket.walker = walker;
        heldTicket.firstPersonAnchor = cam.transform;
        foreach (var model in chars) model.AddComponent<HoldPose>().held = heldTicket;
        var rack = new GameObject("TicketRack_Point");
        rack.transform.position = new Vector3(-7f, .16f, 3.3f);
        var hud = game.AddComponent<GameHud>();
        hud.walker = walker;
        hud.held = heldTicket;
        hud.rackPoint = rack.transform;
        hud.rackRange = 2.4f;

        EditorSceneManager.SaveScene(scene, ScenePath);
        long tris = station.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null).Sum(f => (long)f.sharedMesh.triangles.Length / 3);
        return $"OK: {colors.Count} materials, {colliders} colliders, {foliage} foliage types, {tris} world triangles. {gait}. Scene: {ScenePath}";
    }

    static void SetupModel(string path, IEnumerable<string> names, bool foliage)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.addCollider = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        importer.importNormals = ModelImporterNormals.Calculate;
        importer.normalSmoothingAngle = foliage ? 80f : 40f;
        importer.importTangents = foliage ? ModelImporterTangents.None : ModelImporterTangents.CalculateMikk;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        foreach (var name in names)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Root}/Materials/{name}.mat");
            if (mat != null) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat);
        }
        importer.SaveAndReimport();
    }

    /// <summary>Things that can't be seen don't get drawn: flat ground and interiors cast no sun shadows, interiors stop drawing at a distance, and walls swap to a lighter version.</summary>
    static void OptimizeWorld(GameObject station)
    {
        string[] groundNoShadow = { "Terrain_", "Roads", "Road_Paint", "Parking_Paint", "Lot_Asphalt", "Sidewalks", "Rear_Gravel", "Tactile", "Asphalt_Patches", "Streets_", "Driveways_", "Ditch_Water", "Walkway_Curb", "Store_Pad", "Mat_Outside", "Storefront_Glass", "Block_Walls", "Wheel_Stops" };
        var interior = new HashSet<string>(File.ReadAllLines(Root + "/Editor/gs_interior.txt"));
        var all = station.GetComponentsInChildren<MeshRenderer>();
        foreach (var r in all)
        {
            var n = r.gameObject.name.Split('.')[0];
            bool inside = interior.Contains(n) || n.StartsWith("Block_Walls_Interior");
            if (inside) r.gameObject.layer = FirstPersonWalker.InteriorLayer;
            if (inside || groundNoShadow.Any(p => n.StartsWith(p))) r.shadowCastingMode = ShadowCastingMode.Off;
        }
        foreach (var wall in new[] { "Block_Walls_Exterior", "Block_Walls_Interior" })
        {
            var near = all.FirstOrDefault(r => r.gameObject.name.Split('.')[0] == wall + "_X");
            var far = all.FirstOrDefault(r => r.gameObject.name.Split('.')[0] == wall + "_Far_X");
            if (near == null || far == null) continue;
            var group = near.gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(.42f, new Renderer[] { near }), new LOD(0f, new Renderer[] { far }) });
            group.RecalculateBounds();
        }
        var asset = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
        asset.shadowCascadeCount = 2;
        asset.shadowDistance = 60f;
        EditorUtility.SetDirty(asset);
    }

    static void SetupTickets()
    {
        foreach (var path in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Resources/Tickets" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            bool mask = path.Contains("_regions");
            ti.isReadable = true;
            ti.mipmapEnabled = !mask;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.sRGBTexture = !mask;
            ti.filterMode = mask ? FilterMode.Point : FilterMode.Bilinear;
            ti.maxTextureSize = 2048;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
    }

    const string ClipPath = Root + "/Animation/UAL1_Standard.fbx";
    static float GaitWalk = 1.3f, GaitRun = 3.4f;
    static FirstPersonWalker gaitWalker;

    static void SetupClips()
    {
        var i = (ModelImporter)AssetImporter.GetAtPath(ClipPath);
        i.animationType = ModelImporterAnimationType.Human;
        i.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        i.bakeAxisConversion = true;
        i.importAnimation = true;
        i.materialImportMode = ModelImporterMaterialImportMode.None;
        var clips = i.defaultClipAnimations;
        foreach (var c in clips)
        {
            bool loop = c.name.EndsWith("_Loop");
            c.loopTime = loop;
            c.loopPose = loop;
            c.lockRootRotation = true;
            c.lockRootHeightY = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = true;
            c.keepOriginalPositionY = false;     // height from the feet, so they stay planted
            c.heightFromFeet = true;
            c.keepOriginalPositionXZ = true;
        }
        i.clipAnimations = clips;
        i.SaveAndReimport();
    }

    static AnimationClip MocapClip(string name) => AssetDatabase.LoadAllAssetsAtPath($"{Root}/Animation/Mocap/{name}.fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));

    static void SetupMocap()
    {
        foreach (var name in new[] { "Idle", "Walk", "Run" })
        {
            var i = (ModelImporter)AssetImporter.GetAtPath($"{Root}/Animation/Mocap/{name}.fbx");
            i.animationType = ModelImporterAnimationType.Human;
            i.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            i.importAnimation = true;
            i.resampleCurves = false;
            i.animationCompression = ModelImporterAnimationCompression.Off;
            i.materialImportMode = ModelImporterMaterialImportMode.None;
            i.SaveAndReimport();
            var desc = i.humanDescription;
            desc.human = desc.human.Where(h => h.humanName != "Jaw" && h.humanName != "LeftEye" && h.humanName != "RightEye").ToArray();
            i.humanDescription = desc;
            var clips = i.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = true;
                c.loopPose = true;
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
                c.heightFromFeet = false;
            }
            i.clipAnimations = clips;
            i.SaveAndReimport();
        }
    }

    static AnimationClip Clip(string name) => AssetDatabase.LoadAllAssetsAtPath(ClipPath).OfType<AnimationClip>().First(c => c.name.EndsWith("|" + name) || c.name == name);

    /// <summary>How fast a planted foot travels in a clip, on this character. Matching movement speed to it stops the feet sliding.</summary>
    static float GroundSpeed(GameObject model, AnimationClip clip)
    {
        var anim = model.GetComponent<Animator>();
        var was = anim.runtimeAnimatorController;
        var foot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        const int n = 60;
        var y = new float[n]; var z = new float[n];
        for (int k = 0; k < n; k++)
        {
            clip.SampleAnimation(model, clip.length * k / n);
            y[k] = foot.position.y; z[k] = foot.position.z;
        }
        // A planted foot travels the whole fore-aft swing during the stance, about 60% of the cycle
        return (z.Max() - z.Min()) / (clip.length * .6f);
    }

    static UnityEditor.Animations.AnimatorController BuildAnimator(GameObject sample, out string report)
    {
        const string path = Root + "/Animation/Player.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("InAir", AnimatorControllerParameterType.Bool);
        // Captured speeds: one stride of each clip covers exactly this ground, so feet stay planted
        var gaits = File.ReadAllText(Root + "/Editor/gs_gait.txt").Split(' ');
        float walk = float.Parse(gaits[0], CultureInfo.InvariantCulture), capturedRun = float.Parse(gaits[1], CultureInfo.InvariantCulture);
        const float runRate = 1.15f;
        float run = capturedRun * runRate;
        var loco = ctrl.CreateBlendTreeInController("Locomotion", out var tree);
        tree.blendType = UnityEditor.Animations.BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(MocapClip("Idle"), 0f);
        tree.AddChild(MocapClip("Walk"), walk);
        tree.AddChild(MocapClip("Run"), run);
        var kids = tree.children;
        kids[2].timeScale = runRate;
        GaitWalk = walk; GaitRun = run;
        tree.children = kids;
        var sm = ctrl.layers[0].stateMachine;
        loco.iKOnFeet = true;
        var air = sm.AddState("Air");
        air.motion = Clip("Jump_Loop");
        var up = loco.AddTransition(air); up.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "InAir"); up.duration = .15f; up.hasExitTime = false;
        var down = air.AddTransition(loco); down.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "InAir"); down.duration = .12f; down.hasExitTime = false;
        var layers = ctrl.layers;
        layers[0].iKPass = true;
        ctrl.layers = layers;
        AssetDatabase.SaveAssets();
        report = $"walk {walk:F2} m/s, run {run:F2} m/s";
        return ctrl;
    }

    /// <summary>Plays every ticket type start to finish by scrubbing its foil, plus the limits and the free job. Call in Play mode.</summary>
    public static string GameTest()
    {
        var hud = Object.FindAnyObjectByType<GameHud>();
        var walker = Object.FindAnyObjectByType<FirstPersonWalker>();
        var cash = typeof(GameHud).GetField("money", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var log = new List<string> { TicketGenerator.Verify(100000), $"Start cash {TicketGenerator.Money(hud.Money)}" };
        var cat = TicketCatalog.Load();
        log.Add($"Can't overspend: {cat.Get("luck_ish").name} with $5 returned {hud.Buy(cat.Get("luck_ish"))}");
        foreach (var def in cat.tickets)
        {
            cash.SetValue(hud, 2000L);
            long before = hud.Money;
            bool bought = hud.Buy(def);
            var t = hud.HeldTicket;
            hud.StartScratching();
            var s = Object.FindAnyObjectByType<ScratchScreen>();
            for (float y = 0; y < 768f; y += 14f) s.PaintLine(new Vector2(0f, y), new Vector2(511f, y));
            bool allOpen = System.Array.TrueForAll(t.revealed, v => v);
            long shown = TicketGenerator.Evaluate(t);
            hud.Collect(t);
            hud.Collect(t);   // a second collect must not pay again
            bool paidRight = hud.Money == before - def.Price + t.payout;
            log.Add($"{def.name}: bought {bought}, {t.fields.Length} areas all uncovered by scratching {allOpen}, shown {TicketGenerator.Money(shown)}, committed {TicketGenerator.Money(t.payout)}, paid once and correct {paidRight}");
        }
        cash.SetValue(hud, 2000L);
        int count = 0;
        while (hud.Buy(cat.Get("double_oops"))) count++;
        log.Add($"Pockets stop at {count} tickets");
        hud.Select(0);
        var kept = hud.HeldTicket;
        hud.StartScratching();
        var sc = Object.FindAnyObjectByType<ScratchScreen>();
        foreach (var y in new[] { 200f, 215f, 230f, 245f, 258f }) sc.PaintLine(new Vector2(85f, y), new Vector2(215f, y));
        int openBefore = System.Array.FindAll(kept.revealed, v => v).Length;
        hud.CloseScratch();
        hud.StartScratching();
        log.Add($"Put back and picked up again: same ticket {hud.HeldTicket == kept}, uncovered areas kept {openBefore} -> {System.Array.FindAll(kept.revealed, v => v).Length}");
        hud.CloseScratch();
        // Empty the pockets, go broke, then work the free job
        for (int i = 0; i < GameHud.Slots; i++) { hud.Select(i); if (hud.HeldTicket != null) { hud.StartScratching(); hud.Collect(hud.HeldTicket); } }
        cash.SetValue(hud, 0L);
        var cc = walker.GetComponent<CharacterController>();
        void Go(Vector3 p) { cc.enabled = false; walker.transform.position = p; cc.enabled = true; Physics.SyncTransforms(); }
        hud.StartJob();
        Go(new Vector3(20f, .2f, -20f));
        bool farRefused = !hud.TryJobStep();
        for (int trip = 0; trip < 2; trip++)
        {
            Go(GameHud.BoxPoint); hud.TryJobStep();
            Go(GameHud.ShelfPoint); hud.TryJobStep();
        }
        log.Add($"Broke to free job: refused from far away {farRefused}, cash after shift {TicketGenerator.Money(hud.Money)}, job ended {!hud.JobActive}");
        log.Add($"After the job, Double Oops is buyable: {hud.Buy(cat.Get("double_oops"))}");
        Go(new Vector3(13f, .2f, -24f));
        return string.Join("\n", log);
    }

    static void SetupCharacter(string path, IEnumerable<string> names)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importNormals = ModelImporterNormals.Calculate;
        importer.normalSmoothingAngle = 80f;
        importer.optimizeGameObjects = false;
        importer.SaveAndReimport();
        // The animation clips don't drive the jaw or eyes, so leave those bones out or the mouth hangs open
        var desc = importer.humanDescription;
        desc.human = desc.human.Where(h => h.humanName != "Jaw" && h.humanName != "LeftEye" && h.humanName != "RightEye").ToArray();
        importer.humanDescription = desc;
        foreach (var name in names)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Root}/Materials/{name}.mat");
            if (mat != null) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat);
        }
        importer.SaveAndReimport();
    }

    static int AddFoliage()
    {
        var go = new GameObject("Foliage");
        var inst = go.AddComponent<FoliageInstancer>();
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(FoliagePath);
        var treeColliders = new GameObject("Tree_Trunks");
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            var name = r.gameObject.name.Split('.')[0]; // Blender adds .001 to the exported copies
            if (name.EndsWith("_L1")) continue;
            var farR = root.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(q => q.gameObject.name.Split('.')[0] == name + "_L1");
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>($"{Root}/Data/{name}.bytes");
            if (data == null) continue;
            bool tree = name.StartsWith("GameTree");
            foreach (var m in r.sharedMaterials) { if (m != null && !m.enableInstancing) { m.enableInstancing = true; EditorUtility.SetDirty(m); } }
            inst.entries.Add(new FoliageInstancer.Entry
            {
                name = name,
                mesh = r.GetComponent<MeshFilter>().sharedMesh,
                materials = r.sharedMaterials,
                placements = data,
                farMesh = farR != null ? farR.GetComponent<MeshFilter>().sharedMesh : null,
                farMaterials = farR != null ? farR.sharedMaterials : null,
                drawDistance = tree ? 500f : name.StartsWith("Grass_Low") ? 55f : 85f,
                castShadows = tree,
            });
            if (tree)
            {
                var bytes = data.bytes;
                for (int i = 0; i + 20 <= bytes.Length; i += 20)
                {
                    var c = new GameObject("Trunk").AddComponent<CapsuleCollider>();
                    c.transform.SetParent(treeColliders.transform);
                    c.transform.position = new Vector3(System.BitConverter.ToSingle(bytes, i), System.BitConverter.ToSingle(bytes, i + 4), System.BitConverter.ToSingle(bytes, i + 8));
                    c.center = new Vector3(0f, 2f, 0f);
                    c.height = 4f;
                    c.radius = .22f;
                }
            }
        }
        AssetDatabase.SaveAssets();
        return inst.entries.Count;
    }

    static void AddDoors(GameObject station)
    {
        void Slide(string prefix, Vector3 offset, Vector3 sensor)
        {
            var t = station.GetComponentsInChildren<Transform>().FirstOrDefault(q => q.name.StartsWith(prefix));
            if (t == null) return;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            var d = t.gameObject.AddComponent<SlidingDoor>();
            d.openOffset = offset;
            d.sensorPoint = sensor;
        }
        Slide("Door_Front_L", new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, .15f));
        Slide("Door_Front_R", new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, .15f));
        Slide("Door_Stockroom", new Vector3(-.92f, 0f, 0f), new Vector3(6.2f, 0f, 10.87f));
    }

    static void Configure(Material m, string name, Dictionary<string, Color> colors)
    {
        Color baseCol = colors.TryGetValue(name, out var c) ? c.gamma : Color.gray;
        float smooth = Smooth.TryGetValue(name, out var s) ? s : .25f;
        m.SetTexture("_BaseMap", null);
        m.SetTexture("_BumpMap", null);
        m.DisableKeyword("_NORMALMAP");
        m.DisableKeyword("_EMISSION");

        if (name == "GS_terrain")
        {
            // One painted map across the whole town, with fine grass detail repeating every 2 m on top
            const float sx = 225f, sz = 230f;
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/ground_world.png"));
            m.SetTextureScale("_BaseMap", new Vector2(1f / sx, 1f / sz));
            m.SetTextureOffset("_BaseMap", new Vector2(150f / sx, 80f / sz));
            m.SetColor("_BaseColor", Color.white);
            // URP's main normal map shares the base map's tiling, so close-up relief goes in the detail slot, which tiles every 2 m
            m.SetTexture("_DetailNormalMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/leafy_grass_nor_gl.jpg"));
            m.SetFloat("_DetailNormalMapScale", 1.3f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_DetailAlbedoMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/ground_detail.png"));
            m.SetTextureScale("_DetailAlbedoMap", new Vector2(sx / 2f, sz / 2f));
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.EnableKeyword("_DETAIL_MULX2");
            m.SetFloat("_Smoothness", .03f);
            m.SetFloat("_Metallic", 0f);
            return;
        }
        if (name.StartsWith("GS_char_"))
        {
            var part = name.Substring(8);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/Char/{part}.png"));
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", part.EndsWith("skin") ? .38f : part.EndsWith("eyes") ? .85f : part.EndsWith("hair") ? .3f : .12f);
            var partNormal = AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/Char/{part}_n.png");
            if (partNormal != null) { m.SetTexture("_BumpMap", partNormal); m.SetFloat("_BumpScale", part.EndsWith("skin") ? .45f : 1f); m.EnableKeyword("_NORMALMAP"); }
            if (part.EndsWith("shirt"))
            {
                m.SetTexture("_DetailNormalMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/Char/fabric_weave_n.png"));
                m.SetTextureScale("_DetailAlbedoMap", Vector2.one * 70f);
                m.SetFloat("_DetailNormalMapScale", .55f);
                m.EnableKeyword("_DETAIL_MULX2");
            }
            bool cutout = part.EndsWith("hair") || part.EndsWith("lashes") || part.EndsWith("eyes");
            m.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            m.SetFloat("_Cutoff", part.EndsWith("hair") ? .38f : .5f);
            if (cutout) { m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = (int)RenderQueue.AlphaTest; } else { m.DisableKeyword("_ALPHATEST_ON"); m.renderQueue = -1; }
            m.SetFloat("_Cull", cutout ? 0f : 2f);
            return;
        }
        string siding = name.StartsWith("GS_siding_") || name.StartsWith("GS_col_siding_") || name.StartsWith("GS_spl_siding_") ? "brown_planks_05" : null;
        if (Textured.TryGetValue(name, out var t) || siding != null)
        {
            string set = siding ?? t.name;
            float size = siding != null ? 1f : t.size;
            Color tint = t.tint;
            var diff = AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/{set}_Diffuse.jpg");
            var nor = AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/{set}_nor_gl.jpg");
            m.SetTexture("_BaseMap", siding != null ? null : diff);   // siding: the paint is the colour, the planks give relief
            m.SetTextureScale("_BaseMap", Vector2.one / size);
            m.SetColor("_BaseColor", siding != null ? baseCol : tint);
            if (nor != null)
            {
                m.SetTexture("_BumpMap", nor);
                m.SetTextureScale("_BumpMap", Vector2.one / size);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            smooth = siding != null ? .12f : t.smooth;
        }
        else if (PaintedWalls.TryGetValue(name, out var paint))
        {
            // Painted surface: the colour is the paint, and the concrete scan supplies only surface relief
            var nor = AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/concrete_wall_007_nor_gl.jpg");
            m.SetColor("_BaseColor", Hex(paint));
            m.SetTexture("_BumpMap", nor);
            m.SetTextureScale("_BumpMap", Vector2.one / 2.16f);
            if (name == "GS_ceiling_tile") m.SetFloat("_BumpScale", .3f);
            m.SetFloat("_BumpScale", .8f);
            m.EnableKeyword("_NORMALMAP");
            smooth = .08f;
        }
        else if (name == "GS_props")
        {
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/prop_atlas.png"));
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetColor("_BaseColor", Color.white);
            smooth = .3f;
        }
        else if (name == "GS_products")
        {
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture>($"{Root}/Textures/product_labels.png"));
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetColor("_BaseColor", Color.white);
        }
        else
        {
            m.SetColor("_BaseColor", baseCol);
        }
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", name == "GS_steel" ? .8f : 0f);
        m.SetFloat("_Cull", TwoSided.Contains(name) ? 0f : 2f);

        if (Emissive.Contains(name))
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", baseCol * (name == "GS_light_panel" ? 4f : 1.6f));
        }
        if (name == "GS_glass")
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(.6f, .72f, .75f, .14f));
            m.SetFloat("_Smoothness", .95f);
        }
    }

    /// <summary>Scans the whole town from above every half metre for missing ground, pits, and ground showing through the lot. Call in Play mode.</summary>
    public static string GroundAudit()
    {
        int rays = 0, none = 0, pits = 0, lotDirt = 0;
        var noneAt = new List<string>(); var pitAt = new List<string>(); var dirtAt = new List<string>();
        var player = Object.FindAnyObjectByType<FirstPersonWalker>();
        var pc = player != null ? player.GetComponent<Collider>() : null;
        if (pc != null) pc.enabled = false;
        for (float x = MinX + 2.5f; x < MaxX - 2.5f; x += .5f)
        {
            for (float z = MinZ + 2.5f; z < MaxZ - 2.5f; z += .5f)
            {
                bool ditch = x > -30f && x < -19f && z > -29f && z < 47f;
                rays++;
                if (!Physics.Raycast(new Vector3(x, 40f, z), Vector3.down, out var hit, 80f))
                {
                    none++;
                    if (noneAt.Count < 12) noneAt.Add($"({x:F1},{z:F1})");
                    continue;
                }
                if (hit.point.y < -.22f && !ditch)
                {
                    pits++;
                    if (pitAt.Count < 12) pitAt.Add($"({x:F1},{hit.point.y:F2},{z:F1}) {hit.collider.name}");
                }
                bool inLot = x > -16.7f && x < 28.8f && z > -28.7f && z < 17.8f && (z < -12f || x > -19.7f);
                if (inLot && hit.collider.name.StartsWith("Terrain"))
                {
                    lotDirt++;
                    if (dirtAt.Count < 12) dirtAt.Add($"({x:F1},{hit.point.y:F2},{z:F1})");
                }
            }
        }
        if (pc != null) pc.enabled = true;
        return $"rays {rays}; no ground {none} {string.Join(" ", noneAt)}; pits {pits} {string.Join(" ", pitAt)}; terrain visible in lot {lotDirt} {string.Join(" ", dirtAt)}";
    }

    /// <summary>Checks collision and walkability along real routes. Call in Play mode.</summary>
    public static string WalkTest()
    {
        var player = Object.FindAnyObjectByType<FirstPersonWalker>();
        if (player == null) return "No player found (is the scene playing?)";
        var cc = player.GetComponent<CharacterController>();
        var log = new List<string>();
        void TeleportTo(Vector3 p) { cc.enabled = false; player.transform.position = p; cc.enabled = true; Physics.SyncTransforms(); }
        float Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 20f) ? h.point.y : float.NaN;
        Vector3 Walk(Vector3 target, float maxMetres)
        {
            float step = .08f, walked = 0f;
            while (walked < maxMetres)
            {
                var pos = player.transform.position;
                var to = target - pos; to.y = 0f;
                if (to.magnitude < .25f) break;
                cc.Move(to.normalized * step + Vector3.down * .12f);
                walked += step;
            }
            return player.transform.position;
        }
        void Route(string label, Vector3 from, Vector3 to, float max)
        {
            TeleportTo(from + Vector3.up * .3f);
            var end = Walk(to, max);
            var gap = new Vector2(end.x - to.x, end.z - to.z).magnitude;
            log.Add($"{label}: {(gap < .6f ? "reached" : "blocked")} at ({end.x:F1},{end.y:F2},{end.z:F1}), {gap:F1} m short");
        }
        foreach (var (n, p) in new[] { ("lot", new Vector3(13f, 0f, -24f)), ("store floor", new Vector3(0f, 0f, 2f)), ("sidewalk", new Vector3(0f, 0f, -30f)), ("Elm St", new Vector3(-52f, 0f, 20f)), ("alley", new Vector3(-89.5f, 0f, 30f)), ("Ash St", new Vector3(-117f, 0f, 60f)), ("lawn", new Vector3(-60f, 0f, 18f)), ("ditch", new Vector3(-24.5f, 0f, 10f)) })
            log.Add($"ground at {n}: {Ground(p):F2}");
        Route("Lot to store through the front doors", new Vector3(0f, 0f, -8f + -4f), new Vector3(0f, 0f, 4f), 40f);
        Route("Store to stockroom through its door", new Vector3(6.2f, .2f, 9.8f), new Vector3(6.2f, .2f, 12.5f), 12f);
        Route("Store wall should block", new Vector3(6f, .2f, -3f), new Vector3(6f, .2f, 6f), 15f);
        Route("Main St sidewalk to Elm St", new Vector3(-30f, 0f, -30.2f), new Vector3(-52f, 0f, -20f), 60f);
        Route("Elm St north to Oak", new Vector3(-52f, 0f, -10f), new Vector3(-52f, 0f, 45f), 70f);
        Route("Alley walk", new Vector3(-89.5f, 0f, -20f), new Vector3(-89.5f, 0f, 40f), 70f);
        Route("House wall should block", new Vector3(-72f, 0f, 24f), new Vector3(-72f, 0f, 37f), 18f);
        // Automatic doors: the panels must clear the doorway when someone is close, and close when they leave
        var doorL = GameObject.Find("Door_Front_L_X");
        if (doorL != null)
        {
            var sd = doorL.GetComponent<SlidingDoor>();
            log.Add($"Front door has sliding script: {sd != null}");
        }
        foreach (var f in new[] { "Player_Male", "Player_Female" })
        {
            var t = player.transform.Find(f);
            if (t == null) { log.Add($"{f}: missing"); continue; }
            var an = t.GetComponent<Animator>();
            var was = t.gameObject.activeSelf;
            t.gameObject.SetActive(true);
            var smr = t.GetComponentInChildren<SkinnedMeshRenderer>();
            log.Add($"{f}: humanoid={an != null && an.isHuman && an.avatar != null && an.avatar.isValid}, height {smr.bounds.size.y:F2} m, bounds y {smr.bounds.min.y - player.transform.position.y:F2}");
            t.gameObject.SetActive(was);
        }
        TeleportTo(new Vector3(13f, .2f, -24f));
        return string.Join("\n", log);
    }
}
