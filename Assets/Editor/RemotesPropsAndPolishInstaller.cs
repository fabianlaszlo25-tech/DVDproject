using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DVDProject.EditorTools
{
    [InitializeOnLoad]
    public static class RemotesPropsAndPolishInstaller
    {
        private const string FlagFilePath = "ProjectSettings/RemotesPropsAndPolishV1_Applied.flag";
        private const string ReportFilePath = "Temp/RemotesPropsInstallReport.txt";

        private const string NewRemotesDir = "Assets/3DAssets/Remotes/NewRemotes";
        private const string RemoteMaterialsDir = "Assets/3DAssets/Remotes/NewRemotes/Materials";
        private const string NewPropsDir = "Assets/3DAssets/Props/NewProps";
        private const string PropMaterialsDir = "Assets/3DAssets/Props/NewProps/Materials";
        private const string GrayedOutMaterialPath = "Assets/materials/M_UnboughtGrayedOut.mat";
        private const string DrawnMaterialPath = "Assets/Shaders/DrawnShader.mat";

        private static readonly string[] TargetScenePaths =
        {
            "Assets/Scenes/01Day.unity",
            "Assets/Scenes/07Arcade.unity",
        };

        private static readonly string[] RemoteFbxNames =
        {
            "Remote_T0_Stock.fbx",
            "Remote_T1_Splitter.fbx",
            "Remote_T2_Grabber.fbx",
            "Remote_T3_Pinball.fbx",
            "Remote_T4_Dino.fbx",
            "Remote_T5_Pong.fbx",
            "Remote_T6_Merger.fbx",
            "Remote_T7_Stacker.fbx",
            "Remote_T8_Eater.fbx",
            "Remote_T9_Blocker.fbx",
            "Remote_T10_SubwaySurfer.fbx",
            "Remote_T11_HillClimb.fbx",
            "Remote_T12_ColorShooter.fbx",
            "Remote_T13_Omni.fbx",
        };

        private struct PropInstallSpec
        {
            public string BuyableName;
            public string ActiveName;
            public string FbxName;
            public float TargetWorldMaxDim;
            public bool IsPermanent;
            public string OverrideDisplayName;

            public PropInstallSpec(
                string buyableName,
                string activeName,
                string fbxName,
                float targetWorldMaxDim,
                bool isPermanent,
                string overrideDisplayName = null)
            {
                BuyableName = buyableName;
                ActiveName = activeName;
                FbxName = fbxName;
                TargetWorldMaxDim = targetWorldMaxDim;
                IsPermanent = isPermanent;
                OverrideDisplayName = overrideDisplayName;
            }
        }

        private static readonly PropInstallSpec[] PropSpecs =
        {
            new PropInstallSpec("Cube_Shelf_Upper_1_Buyable", "Cube_Shelf_Upper_1_Active", "Prop_27_Used_Toothbrush.fbx", 0.185f, true),
            new PropInstallSpec("Cube_Shelf_Upper_2_Buyable", "Cube_Shelf_Upper_2_Active", "Prop_28_Lucky_Rock.fbx", 0.160f, true),
            new PropInstallSpec("Cube_Shelf_Upper_3_Buyable", "Cube_Shelf_Upper_3_Active", "Prop_29_Empty_AntiDepressants.fbx", 0.170f, true),
            new PropInstallSpec("Cube_Shelf_Upper_4_Buyable", "Cube_Shelf_Upper_4_Active", "Prop_30_Empty_Whiskey_Bottle.fbx", 0.245f, true),
            new PropInstallSpec("Cube_Shelf_12_Buyable",      "Cube_Shelf_12_Active",      "Prop_31_AAA_Batteries.fbx", 0.135f, true),
            new PropInstallSpec("Cube_Shelf_13_Buyable",      "Cube_Shelf_13_Active",      "Prop_32_Boxes_Of_Ciggies.fbx", 0.155f, true),
            new PropInstallSpec("Cube_Shelf_14_Buyable",      "Cube_Shelf_14_Active",      "Prop_33_Old_TeddyBear.fbx", 0.225f, true),
            new PropInstallSpec("Cube_Shelf_15_Buyable",      "Cube_Shelf_15_Active",      "Prop_34_Four_Leaf_Clover_Plant.fbx", 0.215f, true),
            new PropInstallSpec("HighInactive",               "HighActive",                "Prop_35_Plant_Based_AntiDepressant.fbx", 0.210f, false),
            new PropInstallSpec("NicotineInactive",           "NicotineActive",            "Prop_36_LipPillows.fbx", 0.135f, false),
            new PropInstallSpec("Cube_Shelf_11_Buyable",      "Cube_Shelf_11_Active",      "Prop_37_Expired_Pill_Dispenser.fbx", 0.175f, true, "Expired Pill Dispenser"),
            new PropInstallSpec("Cube_Shelf_16_Buyable",      "Cube_Shelf_16_Active",      "Prop_38_Questionable_USB_Drive.fbx", 0.135f, true),
            new PropInstallSpec("Cube_Shelf_17_Buyable",      "Cube_Shelf_17_Active",      "Prop_39_Pure_Regret_Paperweight.fbx", 0.145f, true),
            new PropInstallSpec("Cube_Shelf_18_Buyable",      "Cube_Shelf_18_Active",      "Prop_40_Knockoff_Golden_Buddha.fbx", 0.200f, true),
            new PropInstallSpec("Cube_Shelf_19_Buyable",      "Cube_Shelf_19_Active",      "Prop_41_Broken_Nostalgia_Music_Box.fbx", 0.205f, true),
            new PropInstallSpec("Cube_Shelf_Lower_1_Buyable", "Cube_Shelf_Lower_1_Active", "Prop_42_Half_Empty_AntiDepressant.fbx", 0.175f, true),
            new PropInstallSpec("LanternV1_Buyable",          "LanternV1_Active",          "Prop_43_Emotional_Support_Bong.fbx", 0.255f, true),
        };

        private struct MatDef
        {
            public string Name;
            public Color BaseColor;
            public float Metallic;
            public float Smoothness;
            public bool HasEmission;
            public Color EmissionColor;
            public bool IsTransparent;

            public MatDef(
                string name,
                Color baseColor,
                float metallic,
                float smoothness,
                bool hasEmission = false,
                Color emissionColor = default,
                bool isTransparent = false)
            {
                Name = name;
                BaseColor = baseColor;
                Metallic = metallic;
                Smoothness = smoothness;
                HasEmission = hasEmission;
                EmissionColor = emissionColor;
                IsTransparent = isTransparent;
            }
        }

        private static readonly MatDef[] AllModelMaterials =
        {
            new MatDef("Amber_Plastic", new Color(0.865f, 0.5838f, 0.2209f, 0.34f), 0.0f, 0.86f, false, default, true),
            new MatDef("Bat_BlackSleeve", new Color(0.3492f, 0.3492f, 0.3811f, 1.0f), 0.0f, 0.65f),
            new MatDef("Bat_ChromeNub", new Color(0.9309f, 0.9405f, 0.9547f, 1.0f), 0.38f, 0.8f),
            new MatDef("Bat_CopperTop", new Color(0.9309f, 0.7014f, 0.41f, 1.0f), 0.38f, 0.72f),
            new MatDef("Bong_Glass", new Color(0.886f, 0.964f, 0.9822f, 0.34f), 0.0f, 0.96f, false, default, true),
            new MatDef("Bong_TealRim", new Color(0.3811f, 0.865f, 0.8962f, 0.34f), 0.0f, 0.92f, false, default, true),
            new MatDef("Bong_Water", new Color(0.7014f, 0.9063f, 0.964f, 0.34f), 0.0f, 0.95f, false, default, true),
            new MatDef("Brush_BluePlastic", new Color(0.4614f, 0.7736f, 0.9309f, 1.0f), 0.0f, 0.65f),
            new MatDef("Brush_BristleTip", new Color(0.7014f, 0.865f, 0.9163f, 1.0f), 0.0f, 0.38f),
            new MatDef("Brush_WornBristles", new Color(0.9357f, 0.9309f, 0.8962f, 1.0f), 0.0f, 0.38f),
            new MatDef("Buddha_KnockoffGold", new Color(0.9453f, 0.8434f, 0.4614f, 1.0f), 0.38f, 0.72f),
            new MatDef("Buddha_PlinthWood", new Color(0.6012f, 0.4614f, 0.3318f, 1.0f), 0.0f, 0.38f),
            new MatDef("Capsule_Cream", new Color(0.9777f, 0.964f, 0.9261f, 1.0f), 0.0f, 0.72f),
            new MatDef("Capsule_Teal", new Color(0.41f, 0.8434f, 0.8095f, 1.0f), 0.0f, 0.72f),
            new MatDef("Cigarette_Cork", new Color(0.8962f, 0.7354f, 0.5064f, 1.0f), 0.0f, 0.3f),
            new MatDef("Cigarette_Paper", new Color(0.9777f, 0.9731f, 0.9547f, 1.0f), 0.0f, 0.26f),
            new MatDef("Ciggie_PackRed", new Color(0.886f, 0.41f, 0.41f, 1.0f), 0.0f, 0.44f),
            new MatDef("Ciggie_PackWhite", new Color(0.964f, 0.9547f, 0.9309f, 1.0f), 0.0f, 0.4f),
            new MatDef("CloverCarve_Gold", new Color(0.5657f, 0.8434f, 0.618f, 1.0f), 0.0f, 0.5f),
            new MatDef("Clover_Leaf", new Color(0.4366f, 0.8434f, 0.5064f, 1.0f), 0.0f, 0.55f),
            new MatDef("Clover_LuckyLeaf", new Color(0.5271f, 0.9261f, 0.5657f, 1.0f), 0.0f, 0.6f),
            new MatDef("Clover_Stem", new Color(0.4845f, 0.7674f, 0.4614f, 1.0f), 0.0f, 0.48f),
            new MatDef("Dispenser_CartoonYellow", new Color(0.9822f, 0.8962f, 0.4366f, 1.0f), 0.0f, 0.64f),
            new MatDef("Dispenser_EyeBlack", new Color(0.2717f, 0.2717f, 0.2934f, 1.0f), 0.0f, 0.75f),
            new MatDef("Dispenser_EyeWhite", new Color(0.9822f, 0.9822f, 0.9867f, 1.0f), 0.0f, 0.7f),
            new MatDef("Dispenser_InnerMetal", new Color(0.8095f, 0.821f, 0.8434f, 1.0f), 0.35f, 0.64f),
            new MatDef("Dispenser_NeonPink", new Color(0.9547f, 0.5271f, 0.7736f, 1.0f), 0.0f, 0.66f),
            new MatDef("Dispenser_PillWhite", new Color(0.9822f, 0.9822f, 0.9912f, 1.0f), 0.0f, 0.55f),
            new MatDef("Dispenser_SmileRed", new Color(0.9309f, 0.41f, 0.4614f, 1.0f), 0.0f, 0.62f),
            new MatDef("MusicBox_Brass", new Color(0.9357f, 0.8434f, 0.5271f, 1.0f), 0.38f, 0.75f),
            new MatDef("MusicBox_SteelComb", new Color(0.865f, 0.8756f, 0.8962f, 1.0f), 0.38f, 0.72f),
            new MatDef("MusicBox_Velvet", new Color(0.722f, 0.3133f, 0.3811f, 1.0f), 0.0f, 0.12f),
            new MatDef("MusicBox_Walnut", new Color(0.65f, 0.4956f, 0.3492f, 1.0f), 0.0f, 0.5f),
            new MatDef("Paperweight_FeltPad", new Color(0.41f, 0.3811f, 0.3959f, 1.0f), 0.0f, 0.08f),
            new MatDef("Paperweight_Glass", new Color(0.9309f, 0.9731f, 0.9956f, 0.34f), 0.0f, 0.96f, false, default, true),
            new MatDef("Paperweight_RegretCore", new Color(0.3811f, 0.2717f, 0.41f, 1.0f), 0.3f, 0.65f, true, new Color(0.7014f, 0.3492f, 0.6262f, 1f) * 0.9f, false),
            new MatDef("Potting_Soil", new Color(0.4845f, 0.41f, 0.3318f, 1.0f), 0.0f, 0.06f),
            new MatDef("RemSty_ArmorSlate", new Color(0.5657f, 0.5926f, 0.6343f, 1.0f), 0.38f, 0.56f),
            new MatDef("RemSty_Blue", new Color(0.4614f, 0.65f, 0.9547f, 1.0f), 0.0f, 0.62f),
            new MatDef("RemSty_Brass", new Color(0.9261f, 0.8323f, 0.5271f, 1.0f), 0.38f, 0.74f),
            new MatDef("RemSty_Copper", new Color(0.9163f, 0.6944f, 0.5064f, 1.0f), 0.38f, 0.76f),
            new MatDef("RemSty_CyanLED", new Color(0.3811f, 0.9547f, 1.0f, 1.0f), 0.0f, 0.8f, true, new Color(0.3811f, 0.9547f, 1.0f, 1f) * 1.8f, false),
            new MatDef("RemSty_DinoGreen", new Color(0.5271f, 0.7858f, 0.5064f, 1.0f), 0.0f, 0.56f),
            new MatDef("RemSty_DinoOrange", new Color(0.9731f, 0.6944f, 0.3492f, 1.0f), 0.0f, 0.56f),
            new MatDef("RemSty_EaterPurple", new Color(0.6944f, 0.4366f, 0.7858f, 1.0f), 0.0f, 0.58f),
            new MatDef("RemSty_Glass", new Color(0.9063f, 0.964f, 0.9956f, 0.34f), 0.0f, 0.94f, false, default, true),
            new MatDef("RemSty_Green", new Color(0.41f, 0.8267f, 0.5271f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_IR", new Color(0.865f, 0.3133f, 0.41f, 1.0f), 0.0f, 0.86f, true, new Color(0.9309f, 0.3133f, 0.3811f, 1f) * 0.9f, false),
            new MatDef("RemSty_MatteKey", new Color(0.2934f, 0.2934f, 0.3133f, 1.0f), 0.0f, 0.5f),
            new MatDef("RemSty_OffroadRed", new Color(0.8756f, 0.4614f, 0.41f, 1.0f), 0.0f, 0.56f),
            new MatDef("RemSty_OmniCrystal", new Color(0.7014f, 0.964f, 1.0f, 0.34f), 0.0f, 0.95f, true, new Color(0.6262f, 0.9309f, 1.0f, 1f) * 2.0f, true),
            new MatDef("RemSty_OmniTitanium", new Color(0.5271f, 0.5564f, 0.6012f, 1.0f), 0.38f, 0.66f),
            new MatDef("RemSty_PinballBlue", new Color(0.4845f, 0.618f, 0.8434f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_Pink", new Color(0.964f, 0.3811f, 0.6652f, 1.0f), 0.0f, 0.62f),
            new MatDef("RemSty_PrismOrb", new Color(0.9777f, 0.6262f, 0.9777f, 0.34f), 0.0f, 0.92f, true, new Color(0.9777f, 0.6262f, 0.9777f, 1f) * 2.2f, true),
            new MatDef("RemSty_Red", new Color(0.9261f, 0.4366f, 0.4366f, 1.0f), 0.0f, 0.62f),
            new MatDef("RemSty_ShellGray", new Color(0.18f, 0.185f, 0.195f, 1.0f), 0.0f, 0.56f),
            new MatDef("RemSty_Silver", new Color(0.886f, 0.8962f, 0.9163f, 1.0f), 0.38f, 0.72f),
            new MatDef("RemSty_SubwayTeal", new Color(0.3811f, 0.8434f, 0.865f, 1.0f), 0.0f, 0.62f),
            new MatDef("RemSty_WellCharcoal", new Color(0.4366f, 0.4492f, 0.4731f, 1.0f), 0.0f, 0.42f),
            new MatDef("RemSty_White", new Color(0.964f, 0.964f, 0.9731f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_White.001", new Color(0.964f, 0.964f, 0.9731f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_White.002", new Color(0.964f, 0.964f, 0.9731f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_White.003", new Color(0.964f, 0.964f, 0.9731f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_White.004", new Color(0.964f, 0.964f, 0.9731f, 1.0f), 0.0f, 0.6f),
            new MatDef("RemSty_Wood", new Color(0.6944f, 0.5271f, 0.3656f, 1.0f), 0.0f, 0.5f),
            new MatDef("RemSty_Yellow", new Color(0.9777f, 0.9357f, 0.5064f, 1.0f), 0.0f, 0.64f),
            new MatDef("RiverPebble_Gray", new Color(0.6944f, 0.7084f, 0.7354f, 1.0f), 0.0f, 0.28f),
            new MatDef("Rx_Label_Paper", new Color(0.9731f, 0.9686f, 0.95f, 1.0f), 0.0f, 0.24f),
            new MatDef("Rx_WhiteCap", new Color(0.964f, 0.964f, 0.9731f, 1.0f), 0.0f, 0.58f),
            new MatDef("Stash_AshTip", new Color(0.4845f, 0.4731f, 0.4845f, 1.0f), 0.0f, 0.08f),
            new MatDef("Stash_ClearGlass", new Color(0.9163f, 0.9731f, 0.9453f, 0.34f), 0.0f, 0.94f, false, default, true),
            new MatDef("Stash_ConePaper", new Color(0.9547f, 0.9357f, 0.886f, 1.0f), 0.0f, 0.26f),
            new MatDef("Stash_ConeTip", new Color(0.8095f, 0.722f, 0.5838f, 1.0f), 0.0f, 0.28f),
            new MatDef("Stash_CorkLid", new Color(0.821f, 0.7084f, 0.5469f, 1.0f), 0.0f, 0.2f),
            new MatDef("Stash_EmberGlow", new Color(0.9777f, 0.6012f, 0.2717f, 1.0f), 0.0f, 0.45f, true, new Color(1.0f, 0.5657f, 0.2209f, 1f) * 2.2f, false),
            new MatDef("Stash_HerbBuds", new Color(0.5271f, 0.7354f, 0.4366f, 1.0f), 0.0f, 0.14f),
            new MatDef("Stash_MetalTray", new Color(0.8756f, 0.886f, 0.9063f, 1.0f), 0.38f, 0.74f),
            new MatDef("Teddy_BellyPatch", new Color(0.8756f, 0.821f, 0.722f, 1.0f), 0.0f, 0.18f),
            new MatDef("Teddy_BlackThread", new Color(0.2717f, 0.2717f, 0.2934f, 1.0f), 0.0f, 0.45f),
            new MatDef("Teddy_ButtonEye", new Color(0.3133f, 0.3133f, 0.3318f, 1.0f), 0.0f, 0.78f),
            new MatDef("Teddy_WornBrown", new Color(0.7084f, 0.5838f, 0.4614f, 1.0f), 0.0f, 0.14f),
            new MatDef("Terracotta_Pot", new Color(0.8756f, 0.618f, 0.4845f, 1.0f), 0.0f, 0.24f),
            new MatDef("USB_BlueTongue", new Color(0.41f, 0.68f, 0.9453f, 1.0f), 0.0f, 0.6f),
            new MatDef("USB_BrushedAlum", new Color(0.886f, 0.8962f, 0.9163f, 1.0f), 0.38f, 0.72f),
            new MatDef("USB_DarkPlastic", new Color(0.3811f, 0.3959f, 0.4236f, 1.0f), 0.0f, 0.55f),
            new MatDef("USB_GoldPins", new Color(0.9547f, 0.865f, 0.5064f, 1.0f), 0.38f, 0.8f),
            new MatDef("USB_RedLED", new Color(1.0f, 0.4366f, 0.3492f, 1.0f), 0.0f, 0.55f, true, new Color(1.0f, 0.4366f, 0.3492f, 1f) * 2.0f, false),
            new MatDef("Whiskey_FoilCap", new Color(0.8962f, 0.7977f, 0.5064f, 1.0f), 0.38f, 0.7f),
            new MatDef("Whiskey_Glass", new Color(0.9453f, 0.7341f, 0.5542f, 0.34f), 0.0f, 0.94f, false, default, true),
            new MatDef("Whiskey_Label", new Color(0.9547f, 0.9261f, 0.8543f, 1.0f), 0.0f, 0.28f),
            new MatDef("Zyn_BluePlastic", new Color(0.41f, 0.6343f, 0.865f, 1.0f), 0.0f, 0.72f),
            new MatDef("Zyn_Pouch", new Color(0.9822f, 0.9777f, 0.9593f, 1.0f), 0.0f, 0.28f),
            new MatDef("Zyn_WhitePlastic", new Color(0.9731f, 0.9731f, 0.9822f, 1.0f), 0.0f, 0.7f),
        };

        static RemotesPropsAndPolishInstaller()
        {
            EditorApplication.delayCall += TryAutoInstallOnce;
        }

        private static void TryAutoInstallOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryAutoInstallOnce;
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(FlagFilePath))
            {
                return;
            }

            string dir = Path.GetDirectoryName(FlagFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(FlagFilePath, DateTime.UtcNow.ToString("O"));

            RunInstall();
        }

        [MenuItem("Tools/DVDProject/Apply Remotes, Props, Furnace 5% Dim & Polish")]
        public static void RunInstall()
        {
            var report = new StringBuilder();
            string originalScenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(originalScenePath))
            {
                originalScenePath = "Assets/Scenes/01Day.unity";
            }

            try
            {
                // 1. Darken the 4 Furnace materials by 5% (0.95x) without moving FirePlaceV1
                ApplyFurnace5PercentDarker(report);

                // 2. Create/Update all 94 clean URP materials
                Dictionary<string, Material> matMap = EnsureAllMaterials();
                report.AppendLine($"Created/updated {matMap.Count} URP remote/prop materials.");

                Material drawnMat = AssetDatabase.LoadAssetAtPath<Material>(DrawnMaterialPath);
                Material grayedOutMat = AssetDatabase.LoadAssetAtPath<Material>(GrayedOutMaterialPath);
                if (drawnMat == null) throw new InvalidOperationException($"DrawnShader.mat missing at {DrawnMaterialPath}");
                if (grayedOutMat == null) throw new InvalidOperationException($"M_UnboughtGrayedOut.mat missing at {GrayedOutMaterialPath}");

                // 3. Import & remap all 14 Remote FBXs + build all 14 remote_tier0..13 prefabs
                GameObject[] remotePrefabs = new GameObject[14];
                for (int i = 0; i < 14; i++)
                {
                    string fbxPath = $"{NewRemotesDir}/{RemoteFbxNames[i]}";
                    GameObject fbxAsset = ImportAndRemapFbx(fbxPath, matMap);
                    remotePrefabs[i] = BuildOrUpdateRemotePrefab(i, fbxAsset, matMap, drawnMat, report);
                }

                // 4. Import & remap all 17 Prop/Consumable FBXs
                var propFbxAssets = new Dictionary<string, GameObject>(StringComparer.Ordinal);
                foreach (PropInstallSpec spec in PropSpecs)
                {
                    if (propFbxAssets.ContainsKey(spec.FbxName)) continue;
                    string fbxPath = $"{NewPropsDir}/{spec.FbxName}";
                    propFbxAssets[spec.FbxName] = ImportAndRemapFbx(fbxPath, matMap);
                }
                report.AppendLine($"Imported and remapped {propFbxAssets.Count} prop FBXs.");

                AssetDatabase.SaveAssets();

                // 5. Apply Remotes, Props, Consumables, and Final Player Tier Rebalance in both scenes
                for (int s = 0; s < TargetScenePaths.Length; s++)
                {
                    InstallInScene(TargetScenePaths[s], remotePrefabs, propFbxAssets, matMap, drawnMat, grayedOutMat, report);
                }

                WorldSpaceUpgradeMenu.ClearThumbnailCache();
                AssetDatabase.SaveAssets();

                if (!string.IsNullOrEmpty(originalScenePath) && SceneManager.GetActiveScene().path != originalScenePath)
                {
                    EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
                }

                report.AppendLine("STATUS: SUCCESS");
                Debug.Log("[RemotesPropsAndPolishInstaller] STATUS: SUCCESS\n" + report);
            }
            catch (Exception ex)
            {
                report.AppendLine("STATUS: EXCEPTION");
                report.AppendLine(ex.ToString());
                Debug.LogException(ex);
            }
            finally
            {
                string rDir = Path.GetDirectoryName(ReportFilePath);
                if (!string.IsNullOrEmpty(rDir)) Directory.CreateDirectory(rDir);
                File.WriteAllText(ReportFilePath, report.ToString());
            }
        }

        private static void ApplyFurnace5PercentDarker(StringBuilder report)
        {
            (string path, Color color)[] furnaceTargets =
            {
                ("Assets/AssetSlop/YughuesFreeMetalMaterials/Materials/M_YFMeM_11 1.mat", new Color(0.5225f, 0.3230f, 0.1995f, 1f)),
                ("Assets/AssetSlop/YughuesFreeMetalMaterials/Materials/M_YFMeM_11 2.mat", new Color(0.8740f, 0.73625f, 0.13775f, 1f)),
                ("Assets/AssetSlop/YughuesFreeMetalMaterials/Materials/M_YFMeM_11 3.mat", new Color(0.7885f, 0.80275f, 0.83125f, 1f)),
                ("Assets/3DAssets/Furnace/Materials/Furnace_Ash.mat",                       new Color(0.2375f, 0.21375f, 0.19665f, 1f)),
            };

            int updated = 0;
            foreach (var item in furnaceTargets)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(item.path);
                if (m == null) continue;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", item.color);
                if (m.HasProperty("_Color")) m.SetColor("_Color", item.color);
                EditorUtility.SetDirty(m);
                updated++;
            }
            report.AppendLine($"Furnace materials dimmed 5% ({updated}/4 updated).");
        }

        private static Dictionary<string, Material> EnsureAllMaterials()
        {
            if (!AssetDatabase.IsValidFolder(RemoteMaterialsDir))
            {
                Directory.CreateDirectory(RemoteMaterialsDir);
                AssetDatabase.Refresh();
            }
            if (!AssetDatabase.IsValidFolder(PropMaterialsDir))
            {
                Directory.CreateDirectory(PropMaterialsDir);
                AssetDatabase.Refresh();
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (MatDef def in AllModelMaterials)
            {
                bool isRemoteMat = def.Name.StartsWith("RemSty_", StringComparison.Ordinal);
                string dir = isRemoteMat ? RemoteMaterialsDir : PropMaterialsDir;
                string path = $"{dir}/{def.Name}.mat";

                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(urpLit) { name = def.Name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                else
                {
                    mat.shader = urpLit;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", def.BaseColor);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", def.BaseColor);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", def.Metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", def.Smoothness);

                if (def.IsTransparent)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", 5f);
                    if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", 10f);
                    if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = 3000;
                }
                else
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", 1f);
                    if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", 0f);
                    if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
                    mat.SetOverrideTag("RenderType", "Opaque");
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = 2000;
                }

                if (def.HasEmission)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", def.EmissionColor);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                dict[def.Name] = mat;
            }

            AssetDatabase.SaveAssets();
            return dict;
        }

        private static GameObject ImportAndRemapFbx(string fbxPath, Dictionary<string, Material> matMap)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath) == null)
            {
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
            }

            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"ModelImporter missing for '{fbxPath}'.");
            }

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var kvp in matMap)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
                importer.AddRemap(id, kvp.Value);
            }
            importer.SaveAndReimport();

            GameObject loaded = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (loaded == null)
            {
                throw new InvalidOperationException($"Failed to load imported FBX at '{fbxPath}'.");
            }
            return loaded;
        }

        private static GameObject BuildOrUpdateRemotePrefab(
            int tierIdx,
            GameObject fbxAsset,
            Dictionary<string, Material> matMap,
            Material drawnMat,
            StringBuilder report)
        {
            string prefabPath = $"Assets/Prefabs/remote_tier{tierIdx}.prefab";
            bool loadedExisting = File.Exists(prefabPath);
            GameObject root = loadedExisting
                ? PrefabUtility.LoadPrefabContents(prefabPath)
                : new GameObject($"remote_tier{tierIdx}");

            try
            {
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;

                // Strip any legacy components from old remote_tier prefabs
                foreach (Collider c in root.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                foreach (MeshRenderer mr in root.GetComponents<MeshRenderer>()) UnityEngine.Object.DestroyImmediate(mr);
                foreach (MeshFilter mf in root.GetComponents<MeshFilter>()) UnityEngine.Object.DestroyImmediate(mf);

                for (int c = root.transform.childCount - 1; c >= 0; c--)
                {
                    UnityEngine.Object.DestroyImmediate(root.transform.GetChild(c).gameObject);
                }

                GameObject modelGo = PrefabUtility.InstantiatePrefab(fbxAsset, root.transform) as GameObject;
                if (modelGo == null)
                {
                    throw new InvalidOperationException($"Failed to instantiate FBX inside '{prefabPath}'.");
                }
                modelGo.name = "Model";

                OrientAndGroundRemoteModel(modelGo, out Bounds b);
                ApplyColorMaterialsAndDrawnShader(modelGo, matMap, drawnMat);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                report.AppendLine($"Remote Prefab T{tierIdx:00}: size={b.size:F3}, min.y={b.min.y:F4}");
            }
            finally
            {
                if (loadedExisting)
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
                else if (root != null)
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            return AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        }

        private static void OrientAndGroundRemoteModel(GameObject modelGo, out Bounds finalBounds)
        {
            Transform tr = modelGo.transform;
            tr.localPosition = Vector3.zero;
            tr.localRotation = Quaternion.identity;
            tr.localScale = Vector3.one;

            // Ensure buttons/body flat (+Y thickness smallest), IR tip pointing +Z
            Renderer tipRend = FindPartContaining(tr, "IR_Window")
                ?? FindPartContaining(tr, "Btn_Power")
                ?? FindPartContaining(tr, "AntennaTip");

            Bounds rawB = ComputeCombinedWorldBounds(modelGo);
            // Pick yaw (0 or 180) so longest horizontal axis is Z and tipRend is on +Z side
            float[] yaws = { 0f, 180f, 90f, 270f };
            Quaternion bestRot = Quaternion.identity;
            float bestScore = float.NegativeInfinity;

            foreach (float ry in yaws)
            {
                tr.localRotation = Quaternion.Euler(0f, ry, 0f);
                Bounds rb = ComputeCombinedWorldBounds(modelGo);
                float lengthAspect = rb.size.z - rb.size.x;
                float tipForward = tipRend != null ? tipRend.bounds.center.z : 0f;
                float score = lengthAspect * 2.0f + tipForward * 4.0f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestRot = tr.localRotation;
                }
            }

            tr.localRotation = bestRot;
            finalBounds = ComputeCombinedWorldBounds(modelGo);

            tr.position += new Vector3(-finalBounds.center.x, -finalBounds.min.y, -finalBounds.center.z);
            finalBounds = ComputeCombinedWorldBounds(modelGo);
        }

        private static void InstallInScene(
            string scenePath,
            GameObject[] remotePrefabs,
            Dictionary<string, GameObject> propFbxAssets,
            Dictionary<string, Material> matMap,
            Material drawnMat,
            Material grayedOutMat,
            StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            bool isArcade = scene.name.IndexOf("Arcade", StringComparison.OrdinalIgnoreCase) >= 0;

            UpgradeManager upgradeManager = FindComponentInScene<UpgradeManager>(scene);
            if (upgradeManager == null)
            {
                throw new InvalidOperationException($"UpgradeManager not found in scene '{scenePath}'.");
            }

            // A) Update SpeedMultiplier (DVD Player) serialized tiers: remove Chrono Overdrive, set T10 = 50x & 5e57
            UpgradePath playerPath = FindOrGetPath(upgradeManager, UpgradeCategory.SpeedMultiplier);
            if (playerPath != null && playerPath.tiers != null)
            {
                while (playerPath.tiers.Count > 11)
                {
                    playerPath.tiers.RemoveAt(playerPath.tiers.Count - 1);
                }
                if (playerPath.tiers.Count >= 11 && playerPath.tiers[10] != null)
                {
                    UpgradeTier t10 = playerPath.tiers[10];
                    t10.tierName = "hvbsdkafzjcvn;skl\\ajSDNLka";
                    t10.multiplierValue = 50f;
                    t10.exactCost = 5e57;
                    t10.cost = float.MaxValue;
                    t10.exactCashMultiplier = 1e38;
                }
            }

            // B) Install all 14 Remotes on Desk & Wire UpgradeManager.RemoteUpgrade
            InstallRemotesInScene(scene, upgradeManager, remotePrefabs, report);

            // C) Install all 17 Props & Consumables in this scene
            int propsUpdated = InstallPropsInScene(scene, isArcade, propFbxAssets, matMap, drawnMat, grayedOutMat, report);

            EditorUtility.SetDirty(upgradeManager);

            // D) Sync DrawnShader database for the scene
            DrawnShaderTool.SetActiveAllSceneObjects();

            // E) Enforce clean scene resting states (only equipped player & T0 remote active; Buyables active, Actives hidden)
            if (playerPath != null && playerPath.tiers != null)
            {
                int eqP = Mathf.Clamp(playerPath.equippedIndex, 0, Mathf.Max(0, playerPath.tiers.Count - 1));
                for (int i = 0; i < playerPath.tiers.Count; i++)
                {
                    if (playerPath.tiers[i]?.worldGameObject != null)
                    {
                        playerPath.tiers[i].worldGameObject.SetActive(i == eqP);
                    }
                }
            }

            UpgradePath remotePath = FindOrGetPath(upgradeManager, UpgradeCategory.RemoteUpgrade);
            if (remotePath != null && remotePath.tiers != null)
            {
                int eqR = Mathf.Clamp(remotePath.equippedIndex, 0, Mathf.Max(0, remotePath.tiers.Count - 1));
                for (int i = 0; i < remotePath.tiers.Count; i++)
                {
                    if (remotePath.tiers[i]?.worldGameObject != null)
                    {
                        remotePath.tiers[i].worldGameObject.SetActive(i == eqR);
                    }
                }
            }

            EnforcePropAndConsumableVisibilityInScene(scene, isArcade);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save scene '{scenePath}'.");
            }

            report.AppendLine($"Scene '{scene.name}' saved successfully (propsUpdated={propsUpdated}).");
        }

        private static void InstallRemotesInScene(
            Scene scene,
            UpgradeManager upgradeManager,
            GameObject[] remotePrefabs,
            StringBuilder report)
        {
            upgradeManager.EnsureRemoteUpgradePath();
            UpgradePath remotePath = FindOrGetPath(upgradeManager, UpgradeCategory.RemoteUpgrade);
            if (remotePath == null)
            {
                throw new InvalidOperationException($"RemoteUpgrade path missing in scene '{scene.name}'.");
            }

            GameObject remoteRoot = FindRemoteRootInScene(scene);
            if (remoteRoot == null)
            {
                throw new InvalidOperationException($"'remote' root object not found in scene '{scene.name}'.");
            }

            // Measure existing remote world placement & desk height
            Vector3 oldWorldCenter = remoteRoot.transform.position;
            float oldMinY = remoteRoot.transform.position.y - 0.01f;
            float targetWorldYaw = 174.8f;

            bool foundOldBounds = false;
            for (int c = 0; c < remoteRoot.transform.childCount; c++)
            {
                Transform ch = remoteRoot.transform.GetChild(c);
                bool wasAct = ch.gameObject.activeSelf;
                ch.gameObject.SetActive(true);
                Renderer[] rs = ch.GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    for (int r = 1; r < rs.Length; r++) b.Encapsulate(rs[r].bounds);
                    if (b.size.sqrMagnitude > 0.00001f)
                    {
                        oldWorldCenter = b.center;
                        oldMinY = b.min.y;
                        targetWorldYaw = ch.eulerAngles.y;
                        foundOldBounds = true;
                        ch.gameObject.SetActive(wasAct);
                        break;
                    }
                }
                ch.gameObject.SetActive(wasAct);
            }

            if (!foundOldBounds)
            {
                Collider rc = remoteRoot.GetComponent<Collider>();
                if (rc != null)
                {
                    oldWorldCenter = rc.bounds.center;
                    oldMinY = rc.bounds.min.y;
                }
            }

            // Delete all old child remote variants cleanly
            for (int c = remoteRoot.transform.childCount - 1; c >= 0; c--)
            {
                GameObject chGo = remoteRoot.transform.GetChild(c).gameObject;
                if (PrefabUtility.IsPartOfPrefabInstance(chGo))
                {
                    PrefabUtility.UnpackPrefabInstance(chGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                UnityEngine.Object.DestroyImmediate(chGo);
            }

            // Clear any accidental collider/renderer directly on remoteRoot except collider (refitted below)
            Renderer rootRend = remoteRoot.GetComponent<Renderer>();
            if (rootRend != null) rootRend.enabled = false;

            while (remotePath.tiers.Count < 14) remotePath.tiers.Add(new UpgradeTier());
            while (remotePath.tiers.Count > 14) remotePath.tiers.RemoveAt(remotePath.tiers.Count - 1);

            int equippedIdx = Mathf.Clamp(remotePath.equippedIndex, 0, 13);
            Vector3 pLossy = remoteRoot.transform.lossyScale;
            float invX = Mathf.Abs(pLossy.x) > 1e-5f ? 1f / pLossy.x : 1f;
            float invY = Mathf.Abs(pLossy.y) > 1e-5f ? 1f / pLossy.y : 1f;
            float invZ = Mathf.Abs(pLossy.z) > 1e-5f ? 1f / pLossy.z : 1f;
            const float desiredWorldScale = 1.12f;

            Bounds t0LocalBounds = new Bounds(Vector3.zero, new Vector3(0.10f, 0.04f, 0.22f));

            for (int i = 0; i < 14; i++)
            {
                GameObject wgo = PrefabUtility.InstantiatePrefab(remotePrefabs[i], remoteRoot.transform) as GameObject;
                if (wgo == null)
                {
                    throw new InvalidOperationException($"Failed to instantiate remote_tier{i} in scene '{scene.name}'.");
                }
                wgo.name = i == 0 ? "RemoteControlTV" : $"RemoteControlTV_Tier{i}";
                wgo.SetActive(true);

                // Zero out local scale compensating for parent remoteRoot non-uniform scale so world proportions stay 1:1
                wgo.transform.rotation = Quaternion.Euler(0f, targetWorldYaw, 0f);
                wgo.transform.localScale = new Vector3(desiredWorldScale * invX, desiredWorldScale * invY, desiredWorldScale * invZ);

                Bounds wb = ComputeCombinedWorldBounds(wgo);
                wgo.transform.position += new Vector3(
                    oldWorldCenter.x - wb.center.x,
                    oldMinY - wb.min.y,
                    oldWorldCenter.z - wb.center.z);

                if (i == 0)
                {
                    Bounds b0 = ComputeCombinedWorldBounds(wgo);
                    t0LocalBounds = TransformWorldBoundsToLocal(remoteRoot.transform, b0);
                }

                UpgradeTier tier = remotePath.tiers[i];
                tier.previewPrefab = remotePrefabs[i];
                tier.worldGameObject = wgo;
                tier.initialWorldScale = wgo.transform.localScale;
                tier.previewPositionOffset = Vector3.zero;
                tier.previewScale = new Vector3(380f, 380f, 380f);
                tier.previewRotation = new Vector3(-35f, 145f, -20f);

                wgo.SetActive(i == equippedIdx);
                EditorUtility.SetDirty(wgo);
            }

            // Refit BoxCollider on remoteRoot to wrap RemoteControlTV cleanly
            BoxCollider remoteBox = remoteRoot.GetComponent<BoxCollider>();
            if (remoteBox == null) remoteBox = remoteRoot.AddComponent<BoxCollider>();
            Vector3 paddedSize = t0LocalBounds.size * 1.15f;
            remoteBox.center = t0LocalBounds.center;
            remoteBox.size = new Vector3(
                Mathf.Max(paddedSize.x, 0.14f * invX),
                Mathf.Max(paddedSize.y, 0.08f * invY),
                Mathf.Max(paddedSize.z, 0.24f * invZ));
            EditorUtility.SetDirty(remoteBox);
            EditorUtility.SetDirty(remoteRoot);

            report.AppendLine(
                $"Scene '{scene.name}': installed 14 Remotes at center=({oldWorldCenter.x:F3}, minY={oldMinY:F3}, {oldWorldCenter.z:F3}), yaw={targetWorldYaw:F1}.");
        }

        private static int InstallPropsInScene(
            Scene scene,
            bool isArcade,
            Dictionary<string, GameObject> propFbxAssets,
            Dictionary<string, Material> matMap,
            Material drawnMat,
            Material grayedOutMat,
            StringBuilder report)
        {
            int count = 0;

            foreach (PropInstallSpec spec in PropSpecs)
            {
                if (!propFbxAssets.TryGetValue(spec.FbxName, out GameObject fbxAsset) || fbxAsset == null)
                {
                    continue;
                }

                float scaleFactor = (isArcade && spec.IsPermanent) ? 0.78f : 1.0f;
                float targetMaxDim = spec.TargetWorldMaxDim * scaleFactor;

                GameObject buyableGo = FindGameObjectInScene(scene, spec.BuyableName);
                GameObject activeGo = FindGameObjectInScene(scene, spec.ActiveName);

                if (buyableGo != null)
                {
                    ReplacePropVisualsOnObject(
                        buyableGo,
                        fbxAsset,
                        targetMaxDim,
                        useGrayedOut: spec.IsPermanent,
                        spec.OverrideDisplayName,
                        matMap,
                        drawnMat,
                        grayedOutMat);
                    count++;
                }

                if (activeGo != null)
                {
                    ReplacePropVisualsOnObject(
                        activeGo,
                        fbxAsset,
                        targetMaxDim,
                        useGrayedOut: false,
                        spec.OverrideDisplayName,
                        matMap,
                        drawnMat,
                        grayedOutMat);
                    count++;
                }
            }

            return count;
        }

        private static void ReplacePropVisualsOnObject(
            GameObject targetGo,
            GameObject fbxAsset,
            float targetMaxDim,
            bool useGrayedOut,
            string overrideDisplayName,
            Dictionary<string, Material> matMap,
            Material drawnMat,
            Material grayedOutMat)
        {
            bool wasActive = targetGo.activeSelf;
            if (!wasActive) targetGo.SetActive(true);

            if (PrefabUtility.IsPartOfPrefabInstance(targetGo))
            {
                PrefabUtility.UnpackPrefabInstance(targetGo, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            // Measure existing resting shelf/table surface and XZ center BEFORE replacing mesh
            bool hasOldBounds = false;
            Bounds oldWorldBounds = default;
            Renderer[] oldRends = targetGo.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < oldRends.Length; i++)
            {
                if (oldRends[i] == null) continue;
                Bounds b = oldRends[i].bounds;
                if (b.size.sqrMagnitude <= 1e-6f) continue;
                if (!hasOldBounds) { oldWorldBounds = b; hasOldBounds = true; }
                else oldWorldBounds.Encapsulate(b);
            }
            if (!hasOldBounds)
            {
                Collider oldCol = targetGo.GetComponentInChildren<Collider>(true);
                if (oldCol != null && oldCol.bounds.size.sqrMagnitude > 1e-6f)
                {
                    oldWorldBounds = oldCol.bounds;
                    hasOldBounds = true;
                }
            }

            Vector3 anchorCenter = hasOldBounds ? oldWorldBounds.center : targetGo.transform.position;
            float anchorMinY = hasOldBounds ? oldWorldBounds.min.y : targetGo.transform.position.y;

            // Remove old placeholder visual children (preserve non-visual children if any)
            for (int c = targetGo.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = targetGo.transform.GetChild(c);
                if (ch.name == "Model" || ch.name.StartsWith("Cylinder", StringComparison.Ordinal) ||
                    ch.name.StartsWith("Glow_", StringComparison.Ordinal) || ch.GetComponent<Renderer>() != null)
                {
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
                }
            }

            // Remove root placeholder primitive MeshRenderer / MeshFilter
            MeshRenderer rootMr = targetGo.GetComponent<MeshRenderer>();
            if (rootMr != null) UnityEngine.Object.DestroyImmediate(rootMr);
            MeshFilter rootMf = targetGo.GetComponent<MeshFilter>();
            if (rootMf != null) UnityEngine.Object.DestroyImmediate(rootMf);

            // Instantiate clean FBX child "Model"
            GameObject modelGo = PrefabUtility.InstantiatePrefab(fbxAsset, targetGo.transform) as GameObject;
            if (modelGo == null)
            {
                throw new InvalidOperationException($"Failed to instantiate '{fbxAsset.name}' under '{targetGo.name}'.");
            }
            modelGo.name = "Model";
            modelGo.transform.localPosition = Vector3.zero;
            modelGo.transform.localRotation = Quaternion.identity;

            // Compensate parent scale so world scale is strictly uniform & exact targetMaxDim
            Vector3 pLossy = targetGo.transform.lossyScale;
            float invX = Mathf.Abs(pLossy.x) > 1e-5f ? 1f / pLossy.x : 1f;
            float invY = Mathf.Abs(pLossy.y) > 1e-5f ? 1f / pLossy.y : 1f;
            float invZ = Mathf.Abs(pLossy.z) > 1e-5f ? 1f / pLossy.z : 1f;

            modelGo.transform.localScale = new Vector3(invX, invY, invZ);
            Bounds unitBounds = ComputeCombinedWorldBounds(modelGo);
            float rawMaxDim = Mathf.Max(unitBounds.size.x, Mathf.Max(unitBounds.size.y, unitBounds.size.z));
            float worldScale = rawMaxDim > 1e-5f ? (targetMaxDim / rawMaxDim) : 1f;
            modelGo.transform.localScale = new Vector3(worldScale * invX, worldScale * invY, worldScale * invZ);

            // Align world bounds so min.y sits flush on shelf surface and XZ is centered on placeholder center
            Bounds placedBounds = ComputeCombinedWorldBounds(modelGo);
            modelGo.transform.position += new Vector3(
                anchorCenter.x - placedBounds.center.x,
                anchorMinY - placedBounds.min.y,
                anchorCenter.z - placedBounds.center.z);

            if (useGrayedOut)
            {
                ApplyGrayedOutAndDrawnShader(modelGo, grayedOutMat, drawnMat);
            }
            else
            {
                ApplyColorMaterialsAndDrawnShader(modelGo, matMap, drawnMat);
            }

            // Refit root BoxCollider around placed world bounds (minimum 0.11m clickable size in world space)
            Bounds finalWorld = ComputeCombinedWorldBounds(modelGo);
            Bounds localColliderBounds = TransformWorldBoundsToLocal(targetGo.transform, finalWorld);
            BoxCollider box = targetGo.GetComponent<BoxCollider>();
            if (box == null)
            {
                foreach (Collider col in targetGo.GetComponents<Collider>())
                {
                    UnityEngine.Object.DestroyImmediate(col);
                }
                box = targetGo.AddComponent<BoxCollider>();
            }
            box.center = localColliderBounds.center;
            box.size = new Vector3(
                Mathf.Max(localColliderBounds.size.x * 1.08f, 0.11f * invX),
                Mathf.Max(localColliderBounds.size.y * 1.08f, 0.11f * invY),
                Mathf.Max(localColliderBounds.size.z * 1.08f, 0.11f * invZ));
            EditorUtility.SetDirty(box);

            // Rename #37 cleanly if specified
            if (!string.IsNullOrEmpty(overrideDisplayName))
            {
                BuyableBoosterProp bbp = targetGo.GetComponent<BuyableBoosterProp>();
                if (bbp != null)
                {
                    bbp.propName = overrideDisplayName;
                    bbp.UpdateHoverText();
                    EditorUtility.SetDirty(bbp);
                }
                BreakablePermanentBooster brk = targetGo.GetComponent<BreakablePermanentBooster>();
                if (brk != null)
                {
                    brk.hoverMessage = $"{overrideDisplayName}\n(Hold Click to Break)";
                    EditorUtility.SetDirty(brk);
                }
                InteractableObject io = targetGo.GetComponent<InteractableObject>();
                if (io != null && bbp == null)
                {
                    io.hoverText = $"{overrideDisplayName}\n(Hold Click to Break)";
                    EditorUtility.SetDirty(io);
                }
            }

            targetGo.SetActive(wasActive);
            EditorUtility.SetDirty(targetGo);
        }

        private static void EnforcePropAndConsumableVisibilityInScene(Scene scene, bool isArcade)
        {
            foreach (PropInstallSpec spec in PropSpecs)
            {
                GameObject buyableGo = FindGameObjectInScene(scene, spec.BuyableName);
                GameObject activeGo = FindGameObjectInScene(scene, spec.ActiveName);
                if (activeGo != null) activeGo.SetActive(false);

                if (buyableGo != null)
                {
                    bool arcadeExcluded = isArcade && (
                        spec.BuyableName == "Cube_Shelf_Upper_1_Buyable" ||
                        spec.BuyableName == "Cube_Shelf_Upper_3_Buyable" ||
                        spec.BuyableName == "Cube_Shelf_Upper_4_Buyable" ||
                        spec.BuyableName == "Cube_Shelf_11_Buyable" ||
                        spec.BuyableName == "Cube_Shelf_13_Buyable");
                    buyableGo.SetActive(!arcadeExcluded);
                }
            }
        }

        private static void ApplyColorMaterialsAndDrawnShader(
            GameObject modelGo,
            Dictionary<string, Material> matMap,
            Material drawnMat)
        {
            foreach (MeshRenderer mr in modelGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] shared = mr.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;

                var mapped = new List<Material>(shared.Length + 1);
                bool hasOpaque = false;

                for (int i = 0; i < shared.Length; i++)
                {
                    Material cur = shared[i];
                    if (cur != null && cur.shader != null && cur.shader.name == "Custom/DrawnShader")
                    {
                        continue;
                    }

                    Material resolved = cur;
                    if (cur != null && matMap.TryGetValue(cur.name, out Material exact))
                    {
                        resolved = exact;
                    }
                    else if (cur != null)
                    {
                        // Handle Unity .001 or " (Instance)" suffixes gracefully
                        string baseName = cur.name.Replace(" (Instance)", "").Trim();
                        if (matMap.TryGetValue(baseName, out Material byBase))
                        {
                            resolved = byBase;
                        }
                    }

                    mapped.Add(resolved);
                    if (resolved == null || resolved.renderQueue < 2500)
                    {
                        hasOpaque = true;
                    }
                }

                if (hasOpaque && drawnMat != null)
                {
                    mapped.Add(drawnMat);
                }

                mr.sharedMaterials = mapped.ToArray();
                EditorUtility.SetDirty(mr);
            }
        }

        private static void ApplyGrayedOutAndDrawnShader(
            GameObject modelGo,
            Material grayedOutMat,
            Material drawnMat)
        {
            foreach (MeshRenderer mr in modelGo.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] shared = mr.sharedMaterials;
                int baseSlotCount = 0;
                if (shared != null)
                {
                    for (int i = 0; i < shared.Length; i++)
                    {
                        if (shared[i] != null && shared[i].shader != null && shared[i].shader.name == "Custom/DrawnShader")
                            continue;
                        baseSlotCount++;
                    }
                }
                baseSlotCount = Mathf.Max(1, baseSlotCount);

                Material[] mats = drawnMat != null ? new Material[baseSlotCount + 1] : new Material[baseSlotCount];
                for (int i = 0; i < baseSlotCount; i++)
                {
                    mats[i] = grayedOutMat;
                }
                if (drawnMat != null)
                {
                    mats[baseSlotCount] = drawnMat;
                }
                mr.sharedMaterials = mats;
                EditorUtility.SetDirty(mr);
            }
        }

        private static Bounds TransformWorldBoundsToLocal(Transform space, Bounds worldBounds)
        {
            Vector3 c = worldBounds.center;
            Vector3 e = worldBounds.extents;
            Bounds localB = default;
            bool init = false;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = space.InverseTransformPoint(new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz));
                        if (!init)
                        {
                            localB = new Bounds(pt, Vector3.zero);
                            init = true;
                        }
                        else
                        {
                            localB.Encapsulate(pt);
                        }
                    }
                }
            }
            return localB;
        }

        private static UpgradePath FindOrGetPath(UpgradeManager mgr, UpgradeCategory category)
        {
            if (mgr == null || mgr.upgradePaths == null) return null;
            for (int i = 0; i < mgr.upgradePaths.Count; i++)
            {
                if (mgr.upgradePaths[i] != null && mgr.upgradePaths[i].category == category)
                    return mgr.upgradePaths[i];
            }
            return null;
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private static GameObject FindRemoteRootInScene(Scene scene)
        {
            GameObject interactables = FindGameObjectInScene(scene, "interactables");
            if (interactables != null)
            {
                Transform r = interactables.transform.Find("remote");
                if (r != null) return r.gameObject;
            }
            return FindGameObjectInScene(scene, "remote");
        }

        private static MeshRenderer FindPartContaining(Transform root, string substr)
        {
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.name.IndexOf(substr, StringComparison.OrdinalIgnoreCase) >= 0)
                    return mr;
            }
            return null;
        }

        private static Bounds ComputeCombinedWorldBounds(GameObject go)
        {
            MeshRenderer[] rends = go.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = default;
            bool init = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                Bounds rb = rends[i].bounds;
                if (rb.size.sqrMagnitude <= 1e-8f) continue;
                if (!init) { b = rb; init = true; }
                else b.Encapsulate(rb);
            }
            return init ? b : new Bounds(go.transform.position, new Vector3(0.1f, 0.1f, 0.1f));
        }

        private static GameObject FindGameObjectInScene(Scene scene, string targetName)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform found = FindTransformRecursive(root.transform, targetName);
                if (found != null) return found.gameObject;
            }
            return null;
        }

        private static Transform FindTransformRecursive(Transform parent, string targetName)
        {
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindTransformRecursive(parent.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
