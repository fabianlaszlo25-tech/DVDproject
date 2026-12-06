using UnityEngine;
using UnityEngine.Video;
using System.Collections;
using System.Collections.Generic;
using System.IO;

public enum UpgradeCategory { MoneyMultiplier, SpeedMultiplier, RemoteUpgrade }

[System.Serializable]
public class UpgradeTier
{
    public string tierName;
    public float cost;
    public double exactCost;
    public float multiplierValue;
    public double exactCashMultiplier = 1.0;
    [Tooltip("Optional custom ability description shown in the upgrade menu (used for Remote tiers).")]
    public string customDescription = "";

    public GameObject previewPrefab;
    public Vector3 previewPositionOffset = Vector3.zero;
    public Vector3 previewScale = new Vector3(50f, 50f, 50f);
    public Vector3 previewRotation = Vector3.zero;

    [Header("DVD Video Replacements (WebGL)")]
    [Tooltip("Type the exact file name including extension, e.g., 'dvd1.mp4'")]
    public string dvdVideoFileName;
    public AudioClip dvdMusic;

    [Header("Player & Remote Replacements")]
    public GameObject worldGameObject;
    public Mesh playerMesh1;
    public Mesh playerMesh2;

    [Header("Visual & Booster Upgrades")]
    public Material logoMaterial;
    public BoosterObject booster;
    [HideInInspector] public Vector3 initialWorldScale = Vector3.one;
}

[System.Serializable]
public class UpgradePath
{
    public string pathName;
    public UpgradeCategory category;
    public Transform[] animationTargetPoints;

    [Header("Targets to Update")]
    public VideoPlayer targetVideoPlayer;
    public AudioSource audioSource;
    public Renderer targetRenderer;

    [Header("Static Transition (WebGL)")]
    [Tooltip("Type the exact file name including extension, e.g., 'static.mp4'")]
    public string staticVideoFileName;
    public AudioClip staticSoundEffect;
    public float staticDuration = 0.5f;

    public MeshFilter targetMeshFilter1;
    public MeshFilter targetMeshFilter2;

    public List<UpgradeTier> tiers = new List<UpgradeTier>();
    public int equippedIndex = 0;
    public List<int> unlockedIndices = new List<int>();
    [Tooltip("Highest tier index currently unlocked for purchase in the shop (tiers above this are grayed out until Unknown Number calls).")]
    public int maxAvailableTierIndex = 0;

    public UpgradeTier GetTier(int index)
    {
        if (tiers != null && index >= 0 && index < tiers.Count) return tiers[index];
        return null;
    }
}

public class UpgradeManager : MonoBehaviour
{
    public static UpgradeManager Instance { get; private set; }

    public DVDLogoBouncer bouncer;
    public List<UpgradePath> upgradePaths = new List<UpgradePath>();

    public float worldModelShrinkSpeed = 0.5f;

    private readonly Dictionary<GameObject, Vector3> originalWorldScales = new Dictionary<GameObject, Vector3>();
    private readonly Dictionary<GameObject, Coroutine> activeShrinkCoroutines = new Dictionary<GameObject, Coroutine>();

    public event System.Action<UpgradeCategory, int> OnUpgradePurchasedOrEquipped;

    /// <summary>
    /// Currently equipped Remote tier index (0 to 13 — 1 starter + 13 upgrades):
    /// 0 = Stock Clicker (Base Remote: direct hit impulse + bonus cash + squash/stretch + sparks)
    /// 1 = Mitosis Splitter (Base + splits logo into 2 smaller children that recombine on same-size collision)
    /// 2 = Telekinetic Grabber (After Mitosis, NOT part of Ultimate: hold click to grab & drag logo; wall/corner hits award bounces)
    /// 3 = Pinball Bumper Pro (Base + click empty screen to spawn up to 5 glowing 3D bumpers inside the TV screen)
    /// 4 = Dino Jump Remote (Hold Remote in Focus Mode: Google No-Internet style runner with cacti & birds!)
    /// 5 = Pong Paddle Remote (Hold Remote in Focus Mode: 1-Sided Pong paddle bar defender!)
    /// 6 = Suika Merger Remote (Hold Remote in Focus Mode: Suika Logo Drop & Exponential Merger; remembers board state!)
    /// 7 = Tower Stack Remote (Hold Remote in Focus Mode: Deformed Logo Tower Stacker; scrolls down & shrinks on topple!)
    /// 8 = Fish Frenzy Remote (Hold Remote in Focus Mode: Eat smaller swimming DVD logos & grow endlessly; bigger logos eat you!)
    /// 9 = Block Blast Remote (Hold Remote in Focus Mode: Full-screen 8x8 Block Blast with square DVD logos!)
    /// 10 = Subway Surfer Remote (Hold Remote in Focus Mode: 3 Curved Lanes, Coins, Hurdles, Ramps & Climbable Trains!)
    /// 11 = Hill Climb Remote (Hold Remote in Focus Mode: Curved Line Hills, Left Click Gas, Right Click Brake & Coins!)
    /// 12 = Color Shooter Remote (Hold Remote in Focus Mode: Hold-Drag Slingshot DVD Color Matcher & Suika Bouncer!)
    /// 13 = Omni-Remote 9000 (ULTIMATE Remote: combines Base + Mitosis Splitting + Pinball Bumpers all at once!)
    /// </summary>
    public int ActiveRemoteTier { get; private set; } = 0;

    public bool IsCurrentRemoteOmni => ActiveRemoteTier == 13;
    public bool IsCurrentRemoteBumperCapable => ActiveRemoteTier == 3 || ActiveRemoteTier == 13;
    public bool IsCurrentRemoteMitosisCapable => ActiveRemoteTier == 1 || ActiveRemoteTier == 13;
    public bool IsCurrentRemoteGrabber => ActiveRemoteTier == 2;
    public bool IsCurrentRemoteMinigame => ActiveRemoteTier >= 4 && ActiveRemoteTier <= 12;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else
        {
            Destroy(gameObject);
            return;
        }

        EnsureRemoteUpgradePath();
    }

    void Start()
    {
        EnsureRemoteUpgradePath();

        bool hasSavedUpgrades = RunSaveManager.HasInstance && RunSaveManager.Instance.HasSavedUpgrades;
        if (hasSavedUpgrades)
        {
            RunSaveManager.Instance.ApplySavedUpgradesToManager(this);
        }

        bool isTutorialPrePurchase = TutorialManager.IsTutorialStarterShopActive;
        bool unlockAllArcade = IsArcadeUnlockAllMode() || RunSaveManager.IsNoTutorialTestSandboxActive;

        foreach (var path in upgradePaths)
        {
            if (path == null || path.tiers == null || path.tiers.Count == 0) continue;

            if (unlockAllArcade)
            {
                path.maxAvailableTierIndex = path.tiers.Count - 1;
            }
            else if (isTutorialPrePurchase)
            {
                path.unlockedIndices.Clear();
                path.equippedIndex = -1;
                path.maxAvailableTierIndex = -1;
                if (path.category != UpgradeCategory.RemoteUpgrade)
                {
                    for (int i = 0; i < path.tiers.Count; i++)
                    {
                        if (path.tiers[i] != null && path.tiers[i].worldGameObject != null)
                        {
                            path.tiers[i].worldGameObject.SetActive(false);
                        }
                    }
                }
                else
                {
                    // Keep Tier 0 Remote visual visible on desk (as clickable station) while unowned tiers stay hidden
                    for (int i = 1; i < path.tiers.Count; i++)
                    {
                        if (path.tiers[i] != null && path.tiers[i].worldGameObject != null)
                        {
                            path.tiers[i].worldGameObject.SetActive(false);
                        }
                    }
                    if (path.tiers[0] != null && path.tiers[0].worldGameObject != null)
                    {
                        path.tiers[0].worldGameObject.SetActive(true);
                    }
                }
                continue;
            }
            else if (!hasSavedUpgrades)
            {
                path.maxAvailableTierIndex = 0;
            }

            if (!path.unlockedIndices.Contains(0)) path.unlockedIndices.Add(0);

            int highestOwned = 0;
            for (int i = 0; i < path.unlockedIndices.Count; i++)
            {
                if (path.unlockedIndices[i] > highestOwned) highestOwned = path.unlockedIndices[i];
            }
            if (path.maxAvailableTierIndex < highestOwned)
            {
                path.maxAvailableTierIndex = highestOwned;
            }

            if (!hasSavedUpgrades)
            {
                path.equippedIndex = 0;
            }
            else
            {
                path.equippedIndex = Mathf.Clamp(path.equippedIndex, 0, path.tiers.Count - 1);
            }

            int equippedIdx = path.equippedIndex;
            SnapWorldVisuals(path, equippedIdx);

            if (bouncer != null)
            {
                if (path.category == UpgradeCategory.MoneyMultiplier)
                {
                    bouncer.SetMoneyMultiplier(path.tiers[equippedIdx].multiplierValue);
                }
                else if (path.category == UpgradeCategory.SpeedMultiplier)
                {
                    bouncer.SetSpeedMultiplier(path.tiers[equippedIdx].multiplierValue);
                    double pMult = path.tiers[equippedIdx].exactCashMultiplier > 0.0 ? path.tiers[equippedIdx].exactCashMultiplier : 1.0;
                    bouncer.SetPlayerCashMultiplier(pMult);
                }
                else if (path.category == UpgradeCategory.RemoteUpgrade)
                {
                    double rMult = path.tiers[equippedIdx].exactCashMultiplier > 0.0 ? path.tiers[equippedIdx].exactCashMultiplier : 1.0;
                    bouncer.SetRemoteActiveMultiplier(rMult);
                }
            }

            if (path.category == UpgradeCategory.RemoteUpgrade)
            {
                ActiveRemoteTier = Mathf.Clamp(equippedIdx, 0, path.tiers.Count - 1);
            }

            if (path.category == UpgradeCategory.MoneyMultiplier)
            {
                PlayEquippedDvdVideoImmediate(path, equippedIdx);
                PlayDvdMusicOnPathSources(path, path.tiers[equippedIdx].dvdMusic);
            }
        }

        SetupWorldUpgradeStations();
    }

    /// <summary>
    /// Ensures the 3rd UpgradePath (Remote Upgrades) exists and is populated with all 5 Remote Ability Tiers.
    /// </summary>
    public void EnsureRemoteUpgradePath()
    {
        if (upgradePaths == null) upgradePaths = new List<UpgradePath>();

        UpgradePath remotePath = null;
        for (int i = 0; i < upgradePaths.Count; i++)
        {
            if (upgradePaths[i] == null) continue;
            if (upgradePaths[i].category == UpgradeCategory.RemoteUpgrade ||
                (!string.IsNullOrEmpty(upgradePaths[i].pathName) && upgradePaths[i].pathName.ToLowerInvariant().Contains("remote")))
            {
                remotePath = upgradePaths[i];
                remotePath.category = UpgradeCategory.RemoteUpgrade;
                break;
            }
        }

        if (remotePath == null)
        {
            remotePath = new UpgradePath
            {
                pathName = "remote",
                category = UpgradeCategory.RemoteUpgrade,
                equippedIndex = 0,
                unlockedIndices = new List<int> { 0 },
                tiers = new List<UpgradeTier>()
            };
            upgradePaths.Add(remotePath);
        }

        string[] defaultNames = new string[]
        {
            "Stock Clicker",
            "Mitosis Splitter",
            "Telekinetic Grabber",
            "Pinball Bumper Pro",
            "Dino Jump Remote",
            "Pong Paddle Remote",
            "Suika Merger Remote",
            "Tower Stack Remote",
            "Fish Frenzy Remote",
            "Block Blast Remote",
            "Subway Surfer Remote",
            "Hill Climb Remote",
            "Color Shooter Remote",
            "Omni-Remote 9000"
        };
        float[] defaultCosts = new float[] { 0f, 85f, 190f, 320f, 420f, 520f, 640f, 760f, 880f, 1020f, 1180f, 1350f, 1540f, 1850f };
        float[] defaultMults = new float[] { 1f, 2f, 2.5f, 3f, 3.5f, 4f, 4.5f, 5f, 5.5f, 6f, 6.5f, 7f, 7.5f, 8.5f };
        string[] defaultDescs = new string[]
        {
            "Direct Impulse Hit + Bonus Cash",
            "Splits Logo into 2x Children + Recombines",
            "Hold Logo: Drag Into Walls & Corners to Bounce!",
            "Click Empty Screen: Spawn up to 5 Bumpers",
            "Hold Remote: No-Internet Dino & Bird Jumper!",
            "Hold Remote: 1-Sided Pong Bar Defender!",
            "Hold Remote: Suika Logo Drop & Exponential Merger!",
            "Hold Remote: Deformed Logo Tower Stacker!",
            "Hold Remote: Eat Smaller Logos & Grow Endlessly!",
            "Hold Remote: Full-Screen DVD Block Blast Grid!",
            "Hold Remote: 3-Lane Curved Subway Runner & Trains!",
            "Hold Remote: Curved Line Hill Climber (L-Click Gas / R-Click Brake)!",
            "Hold Remote: Hold-Drag Slingshot Color Matcher!",
            "ULTIMATE: Direct Hit + Mitosis + Bumpers!"
        };

        if (remotePath.tiers == null) remotePath.tiers = new List<UpgradeTier>();

        // Migrate from 3-tier layout (Stock, Mitosis, Pinball) to 5-tier layout first if needed
        if (remotePath.tiers.Count == 3 && remotePath.tiers[2] != null && remotePath.tiers[2].tierName == "Pinball Bumper Pro")
        {
            UpgradeTier oldPinballTier = remotePath.tiers[2];
            UpgradeTier grabberTier = new UpgradeTier
            {
                tierName = defaultNames[2],
                cost = defaultCosts[2],
                multiplierValue = defaultMults[2],
                customDescription = defaultDescs[2],
                previewScale = oldPinballTier.previewScale,
                previewRotation = oldPinballTier.previewRotation
            };
            UpgradeTier omniTier = new UpgradeTier
            {
                tierName = defaultNames[13],
                cost = defaultCosts[13],
                multiplierValue = defaultMults[13],
                customDescription = defaultDescs[13],
                previewScale = oldPinballTier.previewScale,
                previewRotation = oldPinballTier.previewRotation
            };
            remotePath.tiers[2] = grabberTier;
            remotePath.tiers.Add(oldPinballTier);
            remotePath.tiers.Add(omniTier);
        }

        // Migrate from 5-tier layout (where index 4 was Omni-Remote 9000) to 7-tier layout
        if (remotePath.tiers.Count == 5 && remotePath.tiers[4] != null && remotePath.tiers[4].tierName == "Omni-Remote 9000")
        {
            UpgradeTier oldOmniTier = remotePath.tiers[4];
            UpgradeTier dinoTier = new UpgradeTier
            {
                tierName = defaultNames[4],
                cost = defaultCosts[4],
                multiplierValue = defaultMults[4],
                customDescription = defaultDescs[4],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            UpgradeTier pongTier = new UpgradeTier
            {
                tierName = defaultNames[5],
                cost = defaultCosts[5],
                multiplierValue = defaultMults[5],
                customDescription = defaultDescs[5],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            remotePath.tiers[4] = dinoTier;
            remotePath.tiers.Add(pongTier);
            remotePath.tiers.Add(oldOmniTier);
        }

        // Migrate from 7-tier layout (where index 6 was Omni-Remote 9000) to 9-tier layout (inserting Suika & Tower before Omni)
        if (remotePath.tiers.Count == 7 && remotePath.tiers[6] != null && remotePath.tiers[6].tierName == "Omni-Remote 9000")
        {
            UpgradeTier oldOmniTier = remotePath.tiers[6];
            UpgradeTier suikaTier = new UpgradeTier
            {
                tierName = defaultNames[6],
                cost = defaultCosts[6],
                multiplierValue = defaultMults[6],
                customDescription = defaultDescs[6],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            UpgradeTier towerTier = new UpgradeTier
            {
                tierName = defaultNames[7],
                cost = defaultCosts[7],
                multiplierValue = defaultMults[7],
                customDescription = defaultDescs[7],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            remotePath.tiers[6] = suikaTier;
            remotePath.tiers.Add(towerTier);
            remotePath.tiers.Add(oldOmniTier);
        }

        // Migrate from 9-tier layout (where index 8 was Omni-Remote 9000) to 11-tier layout (inserting Fish Frenzy & Block Blast before Omni)
        if (remotePath.tiers.Count == 9 && remotePath.tiers[8] != null && remotePath.tiers[8].tierName == "Omni-Remote 9000")
        {
            UpgradeTier oldOmniTier = remotePath.tiers[8];
            UpgradeTier fishTier = new UpgradeTier
            {
                tierName = defaultNames[8],
                cost = defaultCosts[8],
                multiplierValue = defaultMults[8],
                customDescription = defaultDescs[8],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            UpgradeTier blockBlastTier = new UpgradeTier
            {
                tierName = defaultNames[9],
                cost = defaultCosts[9],
                multiplierValue = defaultMults[9],
                customDescription = defaultDescs[9],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            oldOmniTier.cost = defaultCosts[13];
            oldOmniTier.multiplierValue = defaultMults[13];
            remotePath.tiers[8] = fishTier;
            remotePath.tiers.Add(blockBlastTier);
            remotePath.tiers.Add(oldOmniTier);
        }

        // Migrate from 11-tier layout (where index 10 was Omni-Remote 9000) to 14-tier layout (inserting Subway Surfer, Hill Climb, Color Shooter before Omni)
        if (remotePath.tiers.Count == 11 && remotePath.tiers[10] != null && remotePath.tiers[10].tierName == "Omni-Remote 9000")
        {
            UpgradeTier oldOmniTier = remotePath.tiers[10];
            UpgradeTier subwayTier = new UpgradeTier
            {
                tierName = defaultNames[10],
                cost = defaultCosts[10],
                multiplierValue = defaultMults[10],
                customDescription = defaultDescs[10],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            UpgradeTier hillClimbTier = new UpgradeTier
            {
                tierName = defaultNames[11],
                cost = defaultCosts[11],
                multiplierValue = defaultMults[11],
                customDescription = defaultDescs[11],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            UpgradeTier colorShooterTier = new UpgradeTier
            {
                tierName = defaultNames[12],
                cost = defaultCosts[12],
                multiplierValue = defaultMults[12],
                customDescription = defaultDescs[12],
                previewScale = oldOmniTier.previewScale,
                previewRotation = oldOmniTier.previewRotation
            };
            oldOmniTier.cost = defaultCosts[13];
            oldOmniTier.multiplierValue = defaultMults[13];
            remotePath.tiers[10] = subwayTier;
            remotePath.tiers.Add(hillClimbTier);
            remotePath.tiers.Add(colorShooterTier);
            remotePath.tiers.Add(oldOmniTier);
        }

        while (remotePath.tiers.Count < 14)
        {
            remotePath.tiers.Add(new UpgradeTier());
        }

        UpgradeTier baseRefTier = remotePath.tiers[0];
        if (baseRefTier != null)
        {
            if (baseRefTier.worldGameObject == null)
            {
                GameObject foundRemote = FindRemoteVisualObjectInScene();
                if (foundRemote != null) baseRefTier.worldGameObject = foundRemote;
            }
            if (baseRefTier.previewPrefab == null && baseRefTier.worldGameObject != null)
            {
                baseRefTier.previewPrefab = baseRefTier.worldGameObject;
            }
            if (baseRefTier.previewRotation == Vector3.zero)
            {
                baseRefTier.previewRotation = new Vector3(-28f, 35f, -15f);
            }
        }

        Transform remoteRoot = (baseRefTier != null && baseRefTier.worldGameObject != null)
            ? baseRefTier.worldGameObject.transform.parent
            : null;

        for (int i = 0; i < 14; i++)
        {
            UpgradeTier t = remotePath.tiers[i];
            if (string.IsNullOrEmpty(t.tierName) || t.tierName == "Level 1")
                t.tierName = defaultNames[i];
            if (i > 0 && t.cost <= 0f)
                t.cost = defaultCosts[i];
            else if (i == 0)
                t.cost = 0f;
            if (t.multiplierValue <= 0f)
                t.multiplierValue = defaultMults[i];
            if (string.IsNullOrEmpty(t.customDescription) || i == 2)
                t.customDescription = defaultDescs[i];

            if (baseRefTier != null && i > 0)
            {
                if (t.previewPrefab == null)
                    t.previewPrefab = baseRefTier.previewPrefab != null ? baseRefTier.previewPrefab : baseRefTier.worldGameObject;

                if (t.previewRotation == Vector3.zero && baseRefTier.previewRotation != Vector3.zero)
                    t.previewRotation = baseRefTier.previewRotation;

                // Ensure each tier has its own distinct desk model object so SnapWorldVisuals never disables Tier 0
                if ((t.worldGameObject == null || t.worldGameObject == baseRefTier.worldGameObject) && remoteRoot != null)
                {
                    string expectedName = $"RemoteControlTV_Tier{i}";
                    Transform existingChild = remoteRoot.Find(expectedName);
                    if (existingChild != null)
                    {
                        t.worldGameObject = existingChild.gameObject;
                    }
                    else if (Application.isPlaying && baseRefTier.worldGameObject != null)
                    {
                        GameObject clone = Instantiate(baseRefTier.worldGameObject, remoteRoot);
                        clone.name = expectedName;
                        clone.SetActive(false);
                        t.worldGameObject = clone;
                    }
                }

                if (t.previewScale == new Vector3(50f, 50f, 50f) && baseRefTier.previewScale != Vector3.zero)
                {
                    t.previewScale = baseRefTier.previewScale;
                    t.previewRotation = baseRefTier.previewRotation;
                }
            }
        }

        if (remotePath.unlockedIndices == null) remotePath.unlockedIndices = new List<int>();
        if (!TutorialManager.IsTutorialStarterShopActive && !remotePath.unlockedIndices.Contains(0))
        {
            remotePath.unlockedIndices.Add(0);
        }

        // Also ensure DVD Player (SpeedMultiplier: 11 tiers, 0..10) and DVD Pile (MoneyMultiplier: 12 tiers, 0..11) match target layouts!
        EnsurePlayerAndDvdPathsHaveTargetTiers();
        ApplyDesignDocNamesAndPrices();
    }

    private void ApplyDesignDocNamesAndPrices()
    {
        if (upgradePaths == null) return;

        // Exponential Cookie-Clicker cost ladder up to $1.00 Googol ($1e100) at Tier 13 (approx ~1 hour run)
        double[] sharedCostLadder = new double[]
        {
            0.0,
            30.0,
            600.0,
            8e3,
            8e5,
            4.5e7,
            2.5e10,
            5e13,
            2.5e19,
            5e27,
            2.5e40,
            5e57,
            2.5e81,
            1e100
        };

        // DVD Disc bounce payout ladder ($0.10 -> $0.50 -> $1 -> $5 -> $10 -> $50 -> ... -> $50k)
        double[] discBounceValues = new double[]
        {
            0.1, 0.5, 1.0, 5.0, 10.0, 50.0, 100.0, 500.0, 1000.0, 5000.0, 10000.0, 50000.0
        };

        // DVD Player active/global cash multiplier ladder (multiplicative with disc & remote; 11 tiers 0..10, final T10 gets endgame 1e38 boost)
        double[] playerCashMults = new double[]
        {
            1.0, 2.0, 5.0, 20.0, 100.0, 1e3, 1e5, 1e8, 1e12, 1e18, 1e38
        };

        // Remote active-play cash multiplier ladder (scales full multiplier while focused in TV, gentle idle decay)
        double[] remoteActiveMults = new double[]
        {
            1.0, 2.0, 5.0, 20.0, 100.0, 1e3, 1e4, 1e6, 1e10, 1e16, 1e25, 1e36, 1e55, 1e59
        };

        string[] playerNames = new string[]
        {
            "Pony Erik",
            "Pony Erik HD",
            "CanCung 3A70",
            "LaBigG",
            "BaraSonic HX",
            "Pony Erik Max HD",
            "GRAYHOUND BUSTER",
            "BaraSonic Golden II",
            "CanCung 7hXb4",
            "WaterCooled Pony Pro Max HD +",
            "hvbsdkafzjcvn;skl\\ajSDNLka"
        };

        string[] remoteNames = new string[]
        {
            "Stock Remote",
            "Splitter Remote",
            "Grabber Remote",
            "Pinball Remote",
            "Dino Remote",
            "Pong Remote",
            "Merger Remote",
            "Stacker Remote",
            "Eater Remote",
            "Blocker Remote",
            "Subway Surfer Remote",
            "Hill Climb Remote",
            "Color Shooter Remote",
            "Omni Remote"
        };

        for (int p = 0; p < upgradePaths.Count; p++)
        {
            UpgradePath path = upgradePaths[p];
            if (path == null || path.tiers == null) continue;

            for (int i = 0; i < path.tiers.Count; i++)
            {
                UpgradeTier t = path.tiers[i];
                if (t == null) continue;

                double tierExactCost = sharedCostLadder[Mathf.Min(i, sharedCostLadder.Length - 1)];
                t.exactCost = tierExactCost;
                t.cost = tierExactCost > 3e38 ? float.MaxValue : (float)tierExactCost;

                if (path.category == UpgradeCategory.MoneyMultiplier)
                {
                    double discPayout = discBounceValues[Mathf.Min(i, discBounceValues.Length - 1)];
                    t.multiplierValue = (float)(discPayout / 0.1);
                    t.exactCashMultiplier = 1.0;
                }
                else if (path.category == UpgradeCategory.SpeedMultiplier)
                {
                    if (i < playerNames.Length) t.tierName = playerNames[i];
                    t.exactCashMultiplier = playerCashMults[Mathf.Min(i, playerCashMults.Length - 1)];
                    if (i == 10)
                    {
                        // Final Glitched Player: 50x speed booster and higher cost so the final push takes longer
                        t.multiplierValue = 50f;
                        t.exactCost = 5e57;
                        t.cost = float.MaxValue;
                    }
                }
                else if (path.category == UpgradeCategory.RemoteUpgrade)
                {
                    if (i < remoteNames.Length) t.tierName = remoteNames[i];
                    t.exactCashMultiplier = remoteActiveMults[Mathf.Min(i, remoteActiveMults.Length - 1)];
                }
            }
        }
    }

    public static GameObject FindRemoteVisualObjectInScene()
    {
        if (TVFocusController.Instance != null && TVFocusController.Instance.remoteInteractable != null)
        {
            Transform remRoot = TVFocusController.Instance.remoteInteractable.transform;
            Transform childModel = remRoot.Find("RemoteControlTV");
            if (childModel != null) return childModel.gameObject;
            return remRoot.gameObject;
        }

        TVFocusController anyFocus = FindAnyObjectByType<TVFocusController>(FindObjectsInactive.Include);
        if (anyFocus != null && anyFocus.remoteInteractable != null)
        {
            Transform remRoot = anyFocus.remoteInteractable.transform;
            Transform childModel = remRoot.Find("RemoteControlTV");
            if (childModel != null) return childModel.gameObject;
            return remRoot.gameObject;
        }

        Transform[] allTransforms = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        Transform fallbackChild = null;
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t == null || (!string.IsNullOrEmpty(activeScene) && t.gameObject.scene.name != activeScene)) continue;
            if (string.Equals(t.name, "RemoteControlTV", System.StringComparison.OrdinalIgnoreCase))
            {
                return t.gameObject;
            }
            if (fallbackChild == null && t.name.StartsWith("RemoteControlTV", System.StringComparison.OrdinalIgnoreCase))
            {
                fallbackChild = t;
            }
        }
        return fallbackChild != null ? fallbackChild.gameObject : null;
    }

    private void EnsurePlayerAndDvdPathsHaveTargetTiers()
    {
        for (int p = 0; p < upgradePaths.Count; p++)
        {
            UpgradePath path = upgradePaths[p];
            if (path == null || path.tiers == null || path.tiers.Count == 0) continue;

            if (path.category == UpgradeCategory.SpeedMultiplier)
            {
                if (path.tiers.Count == 10)
                {
                    UpgradeTier prev = path.tiers[9];
                    path.tiers.Add(new UpgradeTier
                    {
                        tierName = "hvbsdkafzjcvn;skl\\ajSDNLka",
                        cost = float.MaxValue,
                        exactCost = 5e57,
                        multiplierValue = 50f,
                        exactCashMultiplier = 1e38,
                        previewPrefab = prev.previewPrefab,
                        previewPositionOffset = prev.previewPositionOffset,
                        previewScale = prev.previewScale,
                        previewRotation = prev.previewRotation,
                        worldGameObject = prev.worldGameObject,
                        logoMaterial = prev.logoMaterial,
                        booster = prev.booster,
                        initialWorldScale = prev.initialWorldScale
                    });
                }
                while (path.tiers.Count > 11)
                {
                    path.tiers.RemoveAt(path.tiers.Count - 1);
                }
            }
            else if (path.category == UpgradeCategory.MoneyMultiplier)
            {
                if (path.tiers.Count == 10)
                {
                    UpgradeTier prev = path.tiers[9];
                    path.tiers.Add(new UpgradeTier
                    {
                        tierName = "Lost Studio Master",
                        cost = 20000f,
                        multiplierValue = 25000f,
                        previewPrefab = prev.previewPrefab,
                        previewPositionOffset = prev.previewPositionOffset,
                        previewScale = prev.previewScale,
                        previewRotation = prev.previewRotation,
                        dvdVideoFileName = prev.dvdVideoFileName,
                        dvdMusic = prev.dvdMusic,
                        logoMaterial = prev.logoMaterial,
                        booster = prev.booster,
                        initialWorldScale = prev.initialWorldScale
                    });
                }
                if (path.tiers.Count == 11)
                {
                    UpgradeTier prev = path.tiers[10];
                    path.tiers.Add(new UpgradeTier
                    {
                        tierName = "Forbidden Criterion Vault",
                        cost = 35000f,
                        multiplierValue = 50000f,
                        previewPrefab = prev.previewPrefab,
                        previewPositionOffset = prev.previewPositionOffset,
                        previewScale = prev.previewScale,
                        previewRotation = prev.previewRotation,
                        dvdVideoFileName = prev.dvdVideoFileName,
                        dvdMusic = prev.dvdMusic,
                        logoMaterial = prev.logoMaterial,
                        booster = prev.booster,
                        initialWorldScale = prev.initialWorldScale
                    });
                }
            }
        }
    }

    public UpgradePath GetPathByCategory(UpgradeCategory category)
    {
        EnsureRemoteUpgradePath();
        for (int i = 0; i < upgradePaths.Count; i++)
        {
            if (upgradePaths[i] != null && upgradePaths[i].category == category)
                return upgradePaths[i];
        }
        return null;
    }

    public int GetPathIndexByCategory(UpgradeCategory category)
    {
        EnsureRemoteUpgradePath();
        for (int i = 0; i < upgradePaths.Count; i++)
        {
            if (upgradePaths[i] != null && upgradePaths[i].category == category)
                return i;
        }
        return 0;
    }

    /// <summary>Minimum price growth between consecutive tiers of the DVD Player / DVD Disc paths (exponential progression).</summary>
    public const float MinTierCostGrowth = 1.75f;

    /// <summary>
    /// Base tier cost after enforcing an exponential progression: each tier costs at least
    /// MinTierCostGrowth x the previous tier on the money/speed (DVD Player / DVD Disc) paths.
    /// </summary>
    public double GetProgressionBaseCost(UpgradeTier tier)
    {
        if (tier == null) return 0.0;
        double exact = tier.exactCost > 0.0 ? tier.exactCost : (double)tier.cost;
        for (int p = 0; p < upgradePaths.Count; p++)
        {
            UpgradePath path = upgradePaths[p];
            if (path == null || path.tiers == null || path.category == UpgradeCategory.RemoteUpgrade) continue;
            int idx = path.tiers.IndexOf(tier);
            if (idx < 0) continue;
            if (idx == 0) return exact;

            double cost = 0.0;
            for (int i = 1; i <= idx; i++)
            {
                UpgradeTier stepTier = path.tiers[i];
                double authored = stepTier != null
                    ? (stepTier.exactCost > 0.0 ? stepTier.exactCost : (double)stepTier.cost)
                    : 0.0;
                double floor = i == 1 ? 1.0 : cost * (double)MinTierCostGrowth;
                cost = System.Math.Max(authored, floor);
            }
            return cost;
        }
        return exact;
    }

    /// <summary>Total unlocked upgrade tiers (above the starter tier) across the DVD Player and DVD Disc paths.</summary>
    public int TotalUnlockedTierCount
    {
        get
        {
            int total = 0;
            for (int p = 0; p < upgradePaths.Count; p++)
            {
                UpgradePath path = upgradePaths[p];
                if (path == null || path.category == UpgradeCategory.RemoteUpgrade || path.unlockedIndices == null) continue;
                int highest = 0;
                for (int i = 0; i < path.unlockedIndices.Count; i++) highest = Mathf.Max(highest, path.unlockedIndices[i]);
                total += highest;
            }
            return total;
        }
    }

    /// <summary>True when BOTH the player and DVD upgrade paths have their final tier unlocked.</summary>
    public bool IsEndgameMaxed
    {
        get
        {
            int checkedPaths = 0;
            for (int p = 0; p < upgradePaths.Count; p++)
            {
                UpgradePath path = upgradePaths[p];
                if (path == null || path.category == UpgradeCategory.RemoteUpgrade || path.tiers == null || path.tiers.Count < 2) continue;
                checkedPaths++;
                if (path.unlockedIndices == null || !path.unlockedIndices.Contains(path.tiers.Count - 1)) return false;
            }
            return checkedPaths >= 2;
        }
    }

    public double GetTierCost(UpgradeTier tier)
    {
        if (tier == null) return 0.0;

        // In Tutorial Starter Store mode, the three starter items dynamically sum to (wallet - $10) so $10 remains after buying all 3
        if (TutorialManager.IsTutorialStarterShopActive && TutorialManager.Instance != null)
        {
            for (int p = 0; p < upgradePaths.Count; p++)
            {
                UpgradePath path = upgradePaths[p];
                if (path != null && path.tiers != null && path.tiers.Count > 0 && path.tiers[0] == tier)
                {
                    return TutorialManager.Instance.GetStarterItemCost(path.category);
                }
            }
        }

        double rawInflation = BarManager.Instance != null ? BarManager.Instance.CurrentInflationMultiplier : 1.0;
        double shopMult = 1.0 + 0.05 * System.Math.Log10(System.Math.Max(1.0, rawInflation));
        double total = GetProgressionBaseCost(tier) * shopMult;
        if (double.IsNaN(total) || double.IsInfinity(total)) return 1e100;
        return total;
    }

    public bool TryPurchaseUpgrade(UpgradePath path, int targetIndex)
    {
        if (path == null || path.tiers == null || targetIndex < 0 || targetIndex >= path.tiers.Count) return false;
        if (!IsTierAvailableToBuy(path, targetIndex)) return false;
        if (path.unlockedIndices.Contains(targetIndex)) return true;

        double cost = GetTierCost(path.tiers[targetIndex]);
        if (bouncer != null && bouncer.TrySpendMoney(cost))
        {
            path.unlockedIndices.Add(targetIndex);
            if (targetIndex > path.maxAvailableTierIndex)
            {
                path.maxAvailableTierIndex = targetIndex;
            }
            if (RunSaveManager.HasInstance)
            {
                RunSaveManager.Instance.RecordItemPurchased();
            }
            return true;
        }
        return false;
    }

    public bool IsArcadeUnlockAllMode()
    {
        return false;
    }

    public bool IsTierAvailableToBuy(UpgradePath path, int tierIndex)
    {
        if (path == null || path.tiers == null || tierIndex < 0 || tierIndex >= path.tiers.Count) return false;
        if (IsArcadeUnlockAllMode() || RunSaveManager.IsNoTutorialTestSandboxActive) return true;
        if (path.unlockedIndices != null && path.unlockedIndices.Contains(tierIndex)) return true;
        return tierIndex <= path.maxAvailableTierIndex;
    }

    public bool CanAffordUpgrade(UpgradePath path, int targetIndex)
    {
        if (!IsTierAvailableToBuy(path, targetIndex)) return false;
        if (path.unlockedIndices != null && path.unlockedIndices.Contains(targetIndex)) return true;
        double wallet = bouncer != null ? bouncer.currentMoney : 0.0;
        return wallet >= GetTierCost(path.tiers[targetIndex]);
    }

    public bool HasAnyLockedTiersRemaining()
    {
        if (upgradePaths == null) return false;
        for (int p = 0; p < upgradePaths.Count; p++)
        {
            UpgradePath path = upgradePaths[p];
            if (path == null || path.tiers == null || path.tiers.Count == 0) continue;
            if (path.maxAvailableTierIndex < path.tiers.Count - 1) return true;
        }
        return false;
    }

    private bool TryGetNextLockedTierWave(out int nextTierIdx, out List<UpgradePath> lockedPaths, out double cheapestNextCost)
    {
        nextTierIdx = int.MaxValue;
        lockedPaths = new List<UpgradePath>();
        cheapestNextCost = double.MaxValue;

        if (upgradePaths == null) return false;

        for (int p = 0; p < upgradePaths.Count; p++)
        {
            UpgradePath path = upgradePaths[p];
            if (path == null || path.tiers == null || path.tiers.Count == 0) continue;

            int candidateIdx = path.maxAvailableTierIndex + 1;
            if (candidateIdx >= 0 && candidateIdx < path.tiers.Count && path.tiers[candidateIdx] != null)
            {
                if (candidateIdx < nextTierIdx) nextTierIdx = candidateIdx;
            }
        }

        if (nextTierIdx == int.MaxValue) return false;

        for (int p = 0; p < upgradePaths.Count; p++)
        {
            UpgradePath path = upgradePaths[p];
            if (path == null || path.tiers == null) continue;
            if (nextTierIdx >= path.tiers.Count || path.tiers[nextTierIdx] == null) continue;
            if (path.maxAvailableTierIndex >= nextTierIdx) continue;

            lockedPaths.Add(path);
            double cost = GetTierCost(path.tiers[nextTierIdx]);
            if (cost < cheapestNextCost) cheapestNextCost = cost;
        }

        return lockedPaths.Count > 0;
    }

    public bool ShouldTriggerNextUnknownUnlockCall(double currentMoney, float elapsedSinceLastWave)
    {
        if (IsArcadeUnlockAllMode() || RunSaveManager.IsNoTutorialTestSandboxActive || TutorialManager.IsTutorialActive) return false;
        if (elapsedSinceLastWave < 10f) return false;

        if (!TryGetNextLockedTierWave(out _, out _, out double nextCost))
        {
            return false;
        }

        if (currentMoney >= nextCost * 0.55) return true;

        bool isFocused = TVFocusController.Instance != null && TVFocusController.Instance.IsInFocusMode;
        return isFocused && elapsedSinceLastWave >= 115f && currentMoney >= nextCost * 0.20;
    }

    public List<string> UnlockNextUpgradeWave()
    {
        List<string> unlockedDescriptions = new List<string>();
        if (!TryGetNextLockedTierWave(out int tierIdx, out List<UpgradePath> wavePaths, out _))
        {
            return unlockedDescriptions;
        }

        for (int i = 0; i < wavePaths.Count; i++)
        {
            UpgradePath path = wavePaths[i];
            if (path == null || tierIdx >= path.tiers.Count) continue;

            path.maxAvailableTierIndex = tierIdx;
            UpgradeTier t = path.tiers[tierIdx];
            if (t != null)
            {
                string catLabel = GetCategoryDisplayLabel(path.category);
                double cost = GetTierCost(t);
                unlockedDescriptions.Add($"- {t.tierName} ({catLabel}, {CurrencyFormatter.Format(cost)})");
            }
        }

        if (WorldSpaceUpgradeMenu.ActiveMenu != null && WorldSpaceUpgradeMenu.ActiveMenu.IsMenuOpen)
        {
            WorldSpaceUpgradeMenu.ActiveMenu.RefreshCurrentCategoryView();
        }

        return unlockedDescriptions;
    }

    public static string GetCategoryDisplayLabel(UpgradeCategory category)
    {
        switch (category)
        {
            case UpgradeCategory.SpeedMultiplier: return "DVD Player";
            case UpgradeCategory.MoneyMultiplier: return "DVD Disc";
            case UpgradeCategory.RemoteUpgrade: return "TV Remote";
            default: return "Upgrade";
        }
    }

    public void SetupWorldUpgradeStations()
    {
        string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        UpgradeTrigger[] triggers = FindObjectsOfType<UpgradeTrigger>(true);
        GameObject dvdPlayersObj = null;
        GameObject dvdsObj = null;
        GameObject remoteObj = null;

        for (int i = 0; i < triggers.Length; i++)
        {
            UpgradeTrigger tr = triggers[i];
            if (tr == null) continue;
            if (!string.IsNullOrEmpty(activeScene) && tr.gameObject.scene.name != activeScene) continue;
            string n = tr.gameObject.name.ToLowerInvariant();
            if (n.Contains("dvdplayersandsuch") || n == "dvdplayersand") dvdPlayersObj = tr.gameObject;
            else if (n.Contains("dvdplayer") && dvdPlayersObj == null) dvdPlayersObj = tr.gameObject;
            else if (n.Contains("dvds")) dvdsObj = tr.gameObject;
            else if (n.Contains("remote")) remoteObj = tr.gameObject;
        }

        if (dvdPlayersObj == null) dvdPlayersObj = GameObject.Find("dvdPlayersandsuch");
        if (dvdPlayersObj != null && dvdPlayersObj.name.IndexOf("dvdPlayersandsuch", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            GameObject legacyDvdPlayers = GameObject.Find("dvdplayers");
            if (legacyDvdPlayers != null && legacyDvdPlayers != dvdPlayersObj)
            {
                foreach (Collider lc in legacyDvdPlayers.GetComponentsInChildren<Collider>(true))
                {
                    if (lc != null) lc.enabled = false;
                }
                InteractableObject lio = legacyDvdPlayers.GetComponent<InteractableObject>();
                if (lio != null) lio.enabled = false;
            }
        }
        if (dvdPlayersObj == null) dvdPlayersObj = GameObject.Find("dvdplayers");
        if (dvdsObj == null) dvdsObj = GameObject.Find("dvds");
        if (dvdsObj == null) dvdsObj = FindRootDvdStackObjectInScene();
        if (remoteObj == null)
        {
            if (TVFocusController.Instance != null && TVFocusController.Instance.remoteInteractable != null)
            {
                remoteObj = TVFocusController.Instance.remoteInteractable.gameObject;
            }
            if (remoteObj == null) remoteObj = GameObject.Find("remote");
        }

        ConfigureStationTrigger(dvdPlayersObj, UpgradeCategory.SpeedMultiplier, "DVD Player Upgrades", repositionToTierBounds: true);
        ConfigureStationTrigger(dvdsObj, UpgradeCategory.MoneyMultiplier, "DVD Disc Upgrades", repositionToTierBounds: true);
        ConfigureStationTrigger(remoteObj, UpgradeCategory.RemoteUpgrade, "Remote Upgrades", repositionToTierBounds: false);
    }

    private void ConfigureStationTrigger(GameObject stationObj, UpgradeCategory category, string hoverLabel, bool repositionToTierBounds)
    {
        if (stationObj == null) return;

        UpgradePath path = GetPathByCategory(category);
        int pathIdx = GetPathIndexByCategory(category);

        // Respect already-baked colliders in the scene (on root or children); only add a fallback BoxCollider if none exist.
        if (stationObj.GetComponentInChildren<Collider>(true) == null)
        {
            if (path != null && TryGetPathVisualBounds(path, out Bounds visualBounds))
            {
                if (repositionToTierBounds && stationObj.transform.childCount == 0)
                {
                    stationObj.transform.position = visualBounds.center;
                    stationObj.transform.rotation = Quaternion.identity;
                    stationObj.transform.localScale = Vector3.one;

                    BoxCollider box = stationObj.AddComponent<BoxCollider>();
                    box.center = Vector3.zero;
                    box.size = visualBounds.size * 1.05f;
                }
                else
                {
                    BoxCollider box = stationObj.AddComponent<BoxCollider>();
                    Vector3 wc = visualBounds.center;
                    Vector3 we = visualBounds.extents;
                    Bounds localBounds = default;
                    bool hasLocal = false;
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sy = -1; sy <= 1; sy += 2)
                        {
                            for (int sz = -1; sz <= 1; sz += 2)
                            {
                                Vector3 localPt = stationObj.transform.InverseTransformPoint(
                                    new Vector3(wc.x + we.x * sx, wc.y + we.y * sy, wc.z + we.z * sz));
                                if (!hasLocal)
                                {
                                    localBounds = new Bounds(localPt, Vector3.zero);
                                    hasLocal = true;
                                }
                                else
                                {
                                    localBounds.Encapsulate(localPt);
                                }
                            }
                        }
                    }
                    box.center = localBounds.center;
                    box.size = localBounds.size * 1.05f;
                }
            }
            else
            {
                stationObj.AddComponent<BoxCollider>();
            }
        }

        UpgradeTrigger trig = stationObj.GetComponent<UpgradeTrigger>();
        if (trig == null) trig = stationObj.AddComponent<UpgradeTrigger>();
        trig.pathIndex = pathIdx;
        trig.useCategoryOverride = true;
        trig.categoryOverride = category;
        trig.targetMenu = WorldSpaceUpgradeMenu.FindBestMenuInstance();
        trig.enabled = true;

        InteractableObject io = stationObj.GetComponent<InteractableObject>();
        if (io == null) io = stationObj.AddComponent<InteractableObject>();
        io.hoverText = hoverLabel;
        // Replace any stale serialized m_PersistentCalls (e.g. old Remote -> PickUpRemote)
        io.onClick = new UnityEngine.Events.UnityEvent();
        io.onClick.AddListener(trig.OpenUpgradeMenu);

        bool shouldBeEnabled = true;
        if (TutorialManager.IsTutorialActive && TutorialManager.Instance != null)
        {
            shouldBeEnabled = TutorialManager.Instance.ShouldStationBeInteractable(category);
        }
        if (shouldBeEnabled && !stationObj.activeSelf)
        {
            stationObj.SetActive(true);
        }
        io.enabled = shouldBeEnabled;
        Collider[] stationCols = stationObj.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < stationCols.Length; i++)
        {
            if (stationCols[i] != null) stationCols[i].enabled = shouldBeEnabled;
        }
    }

    private static GameObject FindRootDvdStackObjectInScene()
    {
        string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        Transform[] allTransforms = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        GameObject childFallback = null;
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t == null || (!string.IsNullOrEmpty(activeScene) && t.gameObject.scene.name != activeScene)) continue;
            if (string.Equals(t.name, "dvdv", System.StringComparison.OrdinalIgnoreCase))
            {
                if (t.parent == null) return t.gameObject;
                if (childFallback == null) childFallback = t.gameObject;
            }
        }
        return childFallback;
    }

    public bool TryGetPathVisualBounds(UpgradePath path, out Bounds combinedBounds)
    {
        combinedBounds = default;
        bool hasAny = false;
        if (path == null || path.tiers == null) return false;

        // Prefer currently active/equipped tier's world model first
        if (path.equippedIndex >= 0 && path.equippedIndex < path.tiers.Count && path.tiers[path.equippedIndex] != null)
        {
            GameObject equippedWgo = path.tiers[path.equippedIndex].worldGameObject;
            if (equippedWgo != null && TryGetHierarchyBounds(equippedWgo, ref combinedBounds))
            {
                hasAny = true;
            }
        }

        if (!hasAny)
        {
            for (int i = 0; i < path.tiers.Count; i++)
            {
                if (path.tiers[i] == null || path.tiers[i].worldGameObject == null) continue;
                GameObject wgo = path.tiers[i].worldGameObject;
                if (TryGetHierarchyBounds(wgo, ref combinedBounds))
                {
                    hasAny = true;
                }
            }
        }

        if (!hasAny && path.category == UpgradeCategory.MoneyMultiplier)
        {
            GameObject dvdvObj = FindRootDvdStackObjectInScene();
            if (dvdvObj != null)
            {
                if (TryGetHierarchyBounds(dvdvObj, ref combinedBounds))
                {
                    hasAny = true;
                }
                else
                {
                    combinedBounds = new Bounds(dvdvObj.transform.position, new Vector3(0.28f, 0.16f, 0.28f));
                    hasAny = true;
                }
            }
        }

        return hasAny;
    }

    public static bool TryGetHierarchyBounds(GameObject root, ref Bounds bounds)
    {
        if (root == null || !root.activeInHierarchy) return false;
        bool hasAny = bounds.size.sqrMagnitude > 0.0001f;
        Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

            Bounds b = r.bounds;
            if (b.size.sqrMagnitude <= 0.0001f) continue;

            if (!hasAny)
            {
                bounds = b;
                hasAny = true;
            }
            else
            {
                bounds.Encapsulate(b);
            }
        }
        return hasAny;
    }

    public BoosterObject GetTierBooster(UpgradeTier tier)
    {
        if (tier == null) return null;
        if (tier.booster != null) return tier.booster;
        if (tier.worldGameObject != null) return tier.worldGameObject.GetComponentInChildren<BoosterObject>(true);
        return null;
    }

    private void UpdateLogoMaterial(UpgradePath path, int targetIndex)
    {
        // Only the DVD player upgrades change the DVD bouncing logo!
        // DVDs (MoneyMultiplier) change the TV screen background video, not the bouncing logo.
        if (path == null || path.category != UpgradeCategory.SpeedMultiplier) return;
        if (path.tiers == null || targetIndex < 0 || targetIndex >= path.tiers.Count) return;

        Material mat = path.tiers[targetIndex].logoMaterial;
        if (mat == null) return;

        Renderer r = path.targetRenderer;
        if (r == null && path.targetMeshFilter1 != null)
        {
            r = path.targetMeshFilter1.GetComponent<Renderer>();
        }

        if (r != null)
        {
            // Only replace the material on the primary 'dvd' renderer (NOT 'dvd/Torus'),
            // so the logo preserves its distinct two-color design while both parts deform together!
            r.material = mat;
        }

        // Also update the primary 'dvd' renderer on any active split child logos
        for (int i = 0; i < DVDLogoBouncer.ActiveLogos.Count; i++)
        {
            DVDLogoBouncer logo = DVDLogoBouncer.ActiveLogos[i];
            if (logo != null && logo.isChildLogo)
            {
                Transform childDvd = logo.transform.Find("dvd");
                Renderer childRend = childDvd != null ? childDvd.GetComponent<Renderer>() : logo.GetComponent<Renderer>();
                if (childRend != null)
                {
                    childRend.material = mat;
                }
            }
        }
    }

    private void UpdateTopDvdPileColor(UpgradePath path, int targetIndex)
    {
        if (path == null || path.category != UpgradeCategory.MoneyMultiplier) return;
        if (path.tiers == null || targetIndex < 0 || targetIndex >= path.tiers.Count) return;

        UpgradeTier tier = path.tiers[targetIndex];
        GameObject previewSource = tier != null ? tier.previewPrefab : null;
        if (previewSource == null) return;

        MeshRenderer[] srcRenderers = previewSource.GetComponentsInChildren<MeshRenderer>(true);
        if (srcRenderers == null || srcRenderers.Length == 0) return;

        Dictionary<string, Material[]> matsByPartName = new Dictionary<string, Material[]>(System.StringComparer.OrdinalIgnoreCase);
        Material[] fallbackMats = null;
        for (int i = 0; i < srcRenderers.Length; i++)
        {
            MeshRenderer sr = srcRenderers[i];
            if (sr == null) continue;
            Material[] shared = sr.sharedMaterials;
            if (shared == null || shared.Length == 0) continue;
            if (fallbackMats == null) fallbackMats = shared;
            if (!matsByPartName.ContainsKey(sr.gameObject.name))
            {
                matsByPartName[sr.gameObject.name] = shared;
            }
        }
        if (fallbackMats == null) return;

        GameObject dvdStackRoot = FindRootDvdStackObjectInScene();
        if (dvdStackRoot == null) return;

        MeshRenderer[] stackRenderers = dvdStackRoot.GetComponentsInChildren<MeshRenderer>(true);
        if (stackRenderers == null || stackRenderers.Length == 0) return;

        // Group child Torus/mesh renderers by their immediate parent disc so we recolor the physically highest disc in the stack
        Dictionary<Transform, List<MeshRenderer>> discGroups = new Dictionary<Transform, List<MeshRenderer>>();
        for (int i = 0; i < stackRenderers.Length; i++)
        {
            MeshRenderer mr = stackRenderers[i];
            if (mr == null || !mr.gameObject.activeInHierarchy || !mr.enabled) continue;
            Transform discParent = mr.transform.parent != null ? mr.transform.parent : mr.transform;
            if (!discGroups.TryGetValue(discParent, out List<MeshRenderer> list))
            {
                list = new List<MeshRenderer>();
                discGroups[discParent] = list;
            }
            list.Add(mr);
        }

        List<MeshRenderer> topDiscRenderers = null;
        float highestY = float.NegativeInfinity;
        foreach (KeyValuePair<Transform, List<MeshRenderer>> kvp in discGroups)
        {
            List<MeshRenderer> group = kvp.Value;
            float avgY = 0f;
            int count = 0;
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i] == null) continue;
                avgY += group[i].bounds.center.y;
                count++;
            }
            if (count == 0) continue;
            avgY /= count;
            if (avgY > highestY)
            {
                highestY = avgY;
                topDiscRenderers = group;
            }
        }

        if (topDiscRenderers == null) return;

        for (int i = 0; i < topDiscRenderers.Count; i++)
        {
            MeshRenderer mr = topDiscRenderers[i];
            if (mr == null) continue;
            if (!matsByPartName.TryGetValue(mr.gameObject.name, out Material[] targetMats))
            {
                targetMats = fallbackMats;
            }
            mr.sharedMaterials = targetMats;
        }
    }

    public void FinalizeEquip(UpgradePath path, int targetIndex)
    {
        int previousIndex = path.equippedIndex;
        path.equippedIndex = targetIndex;

        float newMultiplier = path.tiers[targetIndex].multiplierValue;

        // Revert previous booster if changed
        if (previousIndex >= 0 && previousIndex < path.tiers.Count && previousIndex != targetIndex)
        {
            BoosterObject prevB = GetTierBooster(path.tiers[previousIndex]);
            if (prevB != null) prevB.RevertBooster();
        }

        // Apply new booster
        BoosterObject newB = GetTierBooster(path.tiers[targetIndex]);
        if (newB != null) newB.ApplyBooster();

        // Update logo material if provided
        UpdateLogoMaterial(path, targetIndex);

        if (path.category == UpgradeCategory.MoneyMultiplier)
        {
            if (bouncer != null) bouncer.SetMoneyMultiplier(newMultiplier);
            ApplyWorldVisualsAnimated(path, previousIndex, targetIndex);
            UpdateTopDvdPileColor(path, targetIndex);
            if (path.targetVideoPlayer != null)
            {
                StartCoroutine(PlayVideoTransition(path, targetIndex));
            }
        }
        else if (path.category == UpgradeCategory.SpeedMultiplier)
        {
            if (bouncer != null)
            {
                bouncer.SetSpeedMultiplier(newMultiplier);
                double pMult = path.tiers[targetIndex].exactCashMultiplier > 0.0 ? path.tiers[targetIndex].exactCashMultiplier : 1.0;
                bouncer.SetPlayerCashMultiplier(pMult);
            }
            ApplyWorldVisualsAnimated(path, previousIndex, targetIndex);
        }
        else if (path.category == UpgradeCategory.RemoteUpgrade)
        {
            int newRemoteTier = Mathf.Clamp(targetIndex, 0, path.tiers.Count - 1);
            bool oldSupportsBumpers = (ActiveRemoteTier == 3 || ActiveRemoteTier == 13);
            bool newSupportsBumpers = (newRemoteTier == 3 || newRemoteTier == 13);

            if (oldSupportsBumpers && !newSupportsBumpers)
            {
                ScreenBumper.ClearAllBumpers();
            }
            ActiveRemoteTier = newRemoteTier;
            if (bouncer != null)
            {
                double rMult = path.tiers[targetIndex].exactCashMultiplier > 0.0 ? path.tiers[targetIndex].exactCashMultiplier : 1.0;
                bouncer.SetRemoteActiveMultiplier(rMult);
            }
            ApplyWorldVisualsAnimated(path, previousIndex, targetIndex);
        }

        OnUpgradePurchasedOrEquipped?.Invoke(path.category, targetIndex);

        if (TutorialManager.IsTutorialActive && TutorialManager.Instance != null)
        {
            TutorialManager.Instance.NotifyUpgradePurchasedOrEquipped(path, targetIndex);
        }
    }

    /// <summary>
    /// Called by TVScreenHazard when CRT static malfunction begins so DVD music pauses while static blasts.
    /// </summary>
    public void PauseDvdMusicForStatic()
    {
        UpgradePath dvdPath = GetPathByCategory(UpgradeCategory.MoneyMultiplier);
        if (dvdPath != null)
        {
            StopDvdMusicOnPathSources(dvdPath);
        }
    }

    /// <summary>
    /// Called by TVScreenHazard when the player slaps the TV to fix static malfunction,
    /// restoring the currently equipped DVD's video on bgvideo and resuming its music.
    /// </summary>
    public void ResumeCurrentDvdVideoAndMusic()
    {
        UpgradePath dvdPath = GetPathByCategory(UpgradeCategory.MoneyMultiplier);
        if (dvdPath == null || dvdPath.tiers == null || dvdPath.tiers.Count == 0) return;

        int equippedIdx = Mathf.Clamp(dvdPath.equippedIndex, 0, dvdPath.tiers.Count - 1);
        PlayEquippedDvdVideoImmediate(dvdPath, equippedIdx);
        PlayDvdMusicOnPathSources(dvdPath, dvdPath.tiers[equippedIdx].dvdMusic);
    }

    private void PlayEquippedDvdVideoImmediate(UpgradePath path, int targetIndex)
    {
        if (path == null || path.targetVideoPlayer == null || targetIndex < 0 || targetIndex >= path.tiers.Count)
            return;

        string videoName = path.tiers[targetIndex].dvdVideoFileName;
        bool hasSpecificVideo = false;
        if (!string.IsNullOrEmpty(videoName))
        {
            string fullPath = Path.Combine(Application.streamingAssetsPath, videoName);
#if UNITY_WEBGL && !UNITY_EDITOR
            bool exists = true;
#else
            bool exists = File.Exists(fullPath);
#endif
            if (exists)
            {
                path.targetVideoPlayer.source = VideoSource.Url;
                path.targetVideoPlayer.url = fullPath;
                path.targetVideoPlayer.isLooping = true;
                path.targetVideoPlayer.Play();
                hasSpecificVideo = true;
            }
        }

        if (!hasSpecificVideo && !string.IsNullOrEmpty(path.staticVideoFileName))
        {
            path.targetVideoPlayer.source = VideoSource.Url;
            path.targetVideoPlayer.url = Path.Combine(Application.streamingAssetsPath, path.staticVideoFileName);
            path.targetVideoPlayer.isLooping = true;
            path.targetVideoPlayer.Play();
        }
    }

    private Vector3 CaptureAndGetOriginalScale(GameObject obj)
    {
        if (obj == null) return Vector3.one;
        if (originalWorldScales.TryGetValue(obj, out Vector3 saved) && saved.sqrMagnitude > 0.00001f)
        {
            return saved;
        }
        Vector3 current = obj.transform.localScale;
        if (current.sqrMagnitude > 0.00001f)
        {
            originalWorldScales[obj] = current;
            return current;
        }
        return Vector3.one;
    }

    private void StopShrinkAndRestoreScale(GameObject obj)
    {
        if (obj == null) return;
        if (activeShrinkCoroutines.TryGetValue(obj, out Coroutine running))
        {
            if (running != null) StopCoroutine(running);
            activeShrinkCoroutines.Remove(obj);
        }
        obj.transform.localScale = CaptureAndGetOriginalScale(obj);
    }

    private void SnapWorldVisuals(UpgradePath path, int targetIndex)
    {
        GameObject targetWgo = (targetIndex >= 0 && targetIndex < path.tiers.Count && path.tiers[targetIndex] != null)
            ? path.tiers[targetIndex].worldGameObject
            : null;

        for (int i = 0; i < path.tiers.Count; i++)
        {
            if (path.tiers[i] == null) continue;
            GameObject wgo = path.tiers[i].worldGameObject;
            if (wgo != null)
            {
                CaptureAndGetOriginalScale(wgo);
                StopShrinkAndRestoreScale(wgo);
                wgo.SetActive(wgo == targetWgo);
            }

            BoosterObject b = GetTierBooster(path.tiers[i]);
            if (b != null)
            {
                if (i == targetIndex) b.ApplyBooster();
                else b.RevertBooster();
            }
        }

        UpdateLogoMaterial(path, targetIndex);
        UpdateTopDvdPileColor(path, targetIndex);

        if (path.category == UpgradeCategory.SpeedMultiplier)
        {
            if (path.targetMeshFilter1 != null && path.tiers[targetIndex].playerMesh1 != null)
                path.targetMeshFilter1.mesh = path.tiers[targetIndex].playerMesh1;

            if (path.targetMeshFilter2 != null && path.tiers[targetIndex].playerMesh2 != null)
                path.targetMeshFilter2.mesh = path.tiers[targetIndex].playerMesh2;
        }
    }

    private void ApplyWorldVisualsAnimated(UpgradePath path, int previousIndex, int targetIndex)
    {
        GameObject prevWgo = (previousIndex >= 0 && previousIndex < path.tiers.Count && path.tiers[previousIndex] != null)
            ? path.tiers[previousIndex].worldGameObject
            : null;
        GameObject targetWgo = (targetIndex >= 0 && targetIndex < path.tiers.Count && path.tiers[targetIndex] != null)
            ? path.tiers[targetIndex].worldGameObject
            : null;

        if (targetWgo != null)
        {
            CaptureAndGetOriginalScale(targetWgo);
            StopShrinkAndRestoreScale(targetWgo);
            targetWgo.SetActive(true);
        }

        if (prevWgo != null && prevWgo != targetWgo)
        {
            CaptureAndGetOriginalScale(prevWgo);
            StopShrinkAndRestoreScale(prevWgo);
            if (prevWgo.activeInHierarchy)
            {
                activeShrinkCoroutines[prevWgo] = StartCoroutine(ShrinkAndDisable(prevWgo));
            }
            else
            {
                prevWgo.SetActive(false);
            }
        }

        for (int i = 0; i < path.tiers.Count; i++)
        {
            if (path.tiers[i] == null) continue;
            GameObject wgo = path.tiers[i].worldGameObject;
            if (wgo == null || wgo == targetWgo || wgo == prevWgo) continue;
            if (wgo.activeSelf && !activeShrinkCoroutines.ContainsKey(wgo))
            {
                wgo.SetActive(false);
            }
        }

        if (path.category == UpgradeCategory.SpeedMultiplier)
        {
            if (path.targetMeshFilter1 != null && path.tiers[targetIndex].playerMesh1 != null)
                path.targetMeshFilter1.mesh = path.tiers[targetIndex].playerMesh1;

            if (path.targetMeshFilter2 != null && path.tiers[targetIndex].playerMesh2 != null)
                path.targetMeshFilter2.mesh = path.tiers[targetIndex].playerMesh2;
        }
    }

    private IEnumerator ShrinkAndDisable(GameObject obj)
    {
        if (obj == null) yield break;
        Vector3 pristineScale = CaptureAndGetOriginalScale(obj);
        float time = 0f;
        while (time < worldModelShrinkSpeed && obj != null)
        {
            float t = time / Mathf.Max(0.01f, worldModelShrinkSpeed);
            obj.transform.localScale = Vector3.Lerp(pristineScale, Vector3.zero, t);
            time += Time.deltaTime;
            yield return null;
        }
        if (obj != null)
        {
            obj.transform.localScale = Vector3.zero;
            obj.SetActive(false);
            obj.transform.localScale = pristineScale;
            activeShrinkCoroutines.Remove(obj);
        }
    }

    private IEnumerator PlayVideoTransition(UpgradePath path, int targetIndex)
    {
        StopDvdMusicOnPathSources(path);

        if (path.targetVideoPlayer != null && !string.IsNullOrEmpty(path.staticVideoFileName))
        {
            path.targetVideoPlayer.source = VideoSource.Url;
            path.targetVideoPlayer.url = Path.Combine(Application.streamingAssetsPath, path.staticVideoFileName);
            path.targetVideoPlayer.isLooping = true;
            path.targetVideoPlayer.Play();

            if (path.audioSource != null && path.staticSoundEffect != null)
            {
                path.audioSource.PlayOneShot(path.staticSoundEffect);
            }

            yield return new WaitForSeconds(path.staticDuration);
        }

        PlayEquippedDvdVideoImmediate(path, targetIndex);
        PlayDvdMusicOnPathSources(path, path.tiers[targetIndex].dvdMusic);
    }

    private void StopDvdMusicOnPathSources(UpgradePath path)
    {
        if (path == null || path.audioSource == null) return;
        path.audioSource.Stop();

        if (path.audioSource.transform.parent != null)
        {
            AudioSource[] siblingScreenSources = path.audioSource.transform.parent.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < siblingScreenSources.Length; i++)
            {
                if (siblingScreenSources[i] != null)
                {
                    siblingScreenSources[i].Stop();
                }
            }
        }
    }

    private void PlayDvdMusicOnPathSources(UpgradePath path, AudioClip clip)
    {
        if (path == null || path.audioSource == null || clip == null) return;

        path.audioSource.clip = clip;
        path.audioSource.loop = true;
        path.audioSource.Play();

        if (path.audioSource.transform.parent != null)
        {
            AudioSource[] siblingScreenSources = path.audioSource.transform.parent.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < siblingScreenSources.Length; i++)
            {
                AudioSource src = siblingScreenSources[i];
                if (src != null && src != path.audioSource)
                {
                    src.clip = clip;
                    src.loop = true;
                    src.Play();
                }
            }
        }
    }
}
