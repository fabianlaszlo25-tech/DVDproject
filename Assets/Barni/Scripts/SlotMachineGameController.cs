using System.Collections;
using UnityEngine;

public class SlotMachineGameController : MonoBehaviour
{
    [Header("Core Subsystems")]
    public BlackjackBalanceManager balanceManager;
    public SlotMachineVisuals visuals;

    [Header("Interactive Controls")]
    public SlotMachineInteractiveElement leverElement;
    public SlotMachineInteractiveElement spinButton;
    public SlotMachineInteractiveElement betDecreaseButton;
    public SlotMachineInteractiveElement betIncreaseButton;
    public SlotMachineInteractiveElement betMinButton;
    public SlotMachineInteractiveElement betMaxButton;

    [Header("Settings")]
    public bool runLogicSelfTestsOnAwake = true;

    [Header("Readability")]
    public bool enableCleanViewWhenFacingMachine = true;
    public float cleanViewMaxDistance = 1.95f;
    public float cleanViewMaxAngle = 45f;

    public SlotMachineLogicEngine Engine { get; private set; }
    public bool IsSpinning { get; private set; }

    private GridCrawlerController playerController;
    private bool hasRequestedCleanView;
    private int currentSpinRoundId = 200000;
    private int winStreakCount;
    private string currentStatusBanner = "PULL LEVER OR PRESS SPIN! (777 = 14x)";

    private void Awake()
    {
        Engine = new SlotMachineLogicEngine();

        if (runLogicSelfTestsOnAwake)
        {
            if (!SlotMachineLogicEngine.RunSelfTests(out string testSummary))
            {
                Debug.LogWarning("[SlotMachine] Self-test warning:\n" + testSummary);
            }
        }

        EnsureSubsystemsAndReferences();
    }

    private void Start()
    {
        EnsureSubsystemsAndReferences();
        if (balanceManager != null)
        {
            balanceManager.EnsureInitialized();
            decimal bal = balanceManager.CurrentBalance;
            if (bal >= 1m && Engine.CurrentBet > bal)
            {
                Engine.SetBetMaxAffordable(bal);
            }
        }

        RefreshAllVisualsAndButtons();
    }

    private void Update()
    {
        UpdateProximityCleanView();
    }

    private void UpdateProximityCleanView()
    {
        if (!enableCleanViewWhenFacingMachine)
        {
            if (hasRequestedCleanView)
            {
                hasRequestedCleanView = false;
                CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
            }
            return;
        }

        if (playerController == null)
        {
            playerController = FindFirstObjectByType<GridCrawlerController>();
        }

        bool shouldRequest = false;
        if (playerController != null)
        {
            Vector3 playerFlat = new Vector3(playerController.transform.position.x, 0f, playerController.transform.position.z);
            Vector3 slotFlat = new Vector3(transform.position.x, 0f, transform.position.z);
            Vector3 toSlot = slotFlat - playerFlat;
            float flatDist = toSlot.magnitude;
            if (flatDist <= cleanViewMaxDistance && flatDist > 0.001f)
            {
                Vector3 playerFwdFlat = new Vector3(playerController.transform.forward.x, 0f, playerController.transform.forward.z).normalized;
                float angle = Vector3.Angle(playerFwdFlat, toSlot.normalized);
                shouldRequest = angle <= cleanViewMaxAngle;
            }
        }

        if (shouldRequest && !hasRequestedCleanView)
        {
            hasRequestedCleanView = true;
            CasinoReadabilityPostProcessOverride.RequestCleanView(this);
        }
        else if (!shouldRequest && hasRequestedCleanView)
        {
            hasRequestedCleanView = false;
            CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
        }
    }

    private void OnDisable()
    {
        IsSpinning = false;
        if (hasRequestedCleanView)
        {
            hasRequestedCleanView = false;
            CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
        }
    }

    private void OnDestroy()
    {
        if (hasRequestedCleanView)
        {
            hasRequestedCleanView = false;
            CasinoReadabilityPostProcessOverride.ReleaseCleanView(this);
        }
    }

    private void EnsureSubsystemsAndReferences()
    {
        if (balanceManager == null)
        {
            balanceManager = GetComponent<BlackjackBalanceManager>();
            if (balanceManager == null)
            {
                balanceManager = FindFirstObjectByType<BlackjackBalanceManager>();
            }
            if (balanceManager == null)
            {
                balanceManager = gameObject.AddComponent<BlackjackBalanceManager>();
            }
        }

        if (visuals == null)
        {
            visuals = GetComponent<SlotMachineVisuals>();
            if (visuals == null) visuals = gameObject.AddComponent<SlotMachineVisuals>();
        }

        SlotMachineInteractiveElement[] all = GetComponentsInChildren<SlotMachineInteractiveElement>(true);
        for (int i = 0; i < all.Length; i++)
        {
            SlotMachineInteractiveElement elem = all[i];
            if (elem == null) continue;
            elem.gameController = this;

            switch (elem.actionType)
            {
                case SlotMachineInteractiveElement.SlotActionType.PullLever:
                    if (leverElement == null) leverElement = elem;
                    break;
                case SlotMachineInteractiveElement.SlotActionType.SpinButton:
                    if (spinButton == null) spinButton = elem;
                    break;
                case SlotMachineInteractiveElement.SlotActionType.BetDecrease:
                    if (betDecreaseButton == null) betDecreaseButton = elem;
                    break;
                case SlotMachineInteractiveElement.SlotActionType.BetIncrease:
                    if (betIncreaseButton == null) betIncreaseButton = elem;
                    break;
                case SlotMachineInteractiveElement.SlotActionType.BetMin:
                    if (betMinButton == null) betMinButton = elem;
                    break;
                case SlotMachineInteractiveElement.SlotActionType.BetMax:
                    if (betMaxButton == null) betMaxButton = elem;
                    break;
            }
        }
    }

    public void OnInteractiveElementClicked(SlotMachineInteractiveElement element)
    {
        if (element == null || IsSpinning) return;

        decimal balance = balanceManager != null ? balanceManager.CurrentBalance : 0m;

        switch (element.actionType)
        {
            case SlotMachineInteractiveElement.SlotActionType.BetDecrease:
                CasinoSoundEffects.PlayButtonClick();
                Engine.StepBetDown();
                currentStatusBanner = $"BET SET TO ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case SlotMachineInteractiveElement.SlotActionType.BetIncrease:
                CasinoSoundEffects.PlayButtonClick();
                Engine.StepBetUp();
                currentStatusBanner = $"BET SET TO ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case SlotMachineInteractiveElement.SlotActionType.BetMin:
                CasinoSoundEffects.PlayButtonClick();
                Engine.SetBetMin();
                currentStatusBanner = $"MIN BET: ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case SlotMachineInteractiveElement.SlotActionType.BetMax:
                CasinoSoundEffects.PlayButtonClick();
                Engine.SetBetMaxAffordable(balance);
                currentStatusBanner = $"MAX AFFORDABLE BET: ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case SlotMachineInteractiveElement.SlotActionType.PullLever:
            case SlotMachineInteractiveElement.SlotActionType.SpinButton:
                if (element.actionType == SlotMachineInteractiveElement.SlotActionType.SpinButton)
                {
                    CasinoSoundEffects.PlayButtonClick();
                }
                TryStartSpin(pulledLever: element.actionType == SlotMachineInteractiveElement.SlotActionType.PullLever);
                break;
        }
    }

    private void TryStartSpin(bool pulledLever)
    {
        if (IsSpinning || balanceManager == null) return;

        decimal balance = balanceManager.CurrentBalance;
        if (balance < 1m)
        {
            if (balanceManager.TryApplyDevHouseGrant(out decimal granted))
            {
                balance = balanceManager.CurrentBalance;
                currentStatusBanner = $"[DEV] OUT OF FUNDS - GRANT +${granted:0}!";
            }
            else
            {
                CasinoSoundEffects.PlayErrorTap();
                currentStatusBanner = "OUT OF FUNDS - EARN MORE MONEY FIRST";
            }
            RefreshAllVisualsAndButtons();
            return;
        }

        if (Engine.CurrentBet > balance)
        {
            CasinoSoundEffects.PlayErrorTap();
            currentStatusBanner = $"NOT ENOUGH MONEY (HAVE ${balance:N0}) - LOWER BET OR CLICK MAX";
            RefreshAllVisualsAndButtons();
            return;
        }

        decimal stake = Engine.CurrentBet;
        if (!balanceManager.TryDeductForBet(stake))
        {
            RefreshAllVisualsAndButtons();
            return;
        }

        if (!Engine.BeginSpin(balance, out SlotSpinResult pendingResult))
        {
            balanceManager.RefundStagedBet(stake);
            RefreshAllVisualsAndButtons();
            return;
        }

        currentSpinRoundId++;
        StartCoroutine(SpinSequenceRoutine(pendingResult, pulledLever));
    }

    private IEnumerator SpinSequenceRoutine(SlotSpinResult pendingResult, bool pulledLever)
    {
        IsSpinning = true;
        currentStatusBanner = $"SPINNING FOR ${pendingResult.CommittedBet:N0}... GOOD LUCK!";
        RefreshAllVisualsAndButtons();

        if (visuals != null)
        {
            // Always animate the classic one-armed lever arm (full pull when pulled, crisp nudge when Spin button pressed)
            StartCoroutine(visuals.PlayLeverPullRoutine());
            yield return StartCoroutine(visuals.SpinReelsAnimatedRoutine(pendingResult.Reel0, pendingResult.Reel1, pendingResult.Reel2));
        }
        else
        {
            yield return new WaitForSeconds(0.5f);
        }

        SlotSpinResult finalResult = Engine.FinalizeSpinAndResolve();

        if (balanceManager != null)
        {
            BlackjackRoundOutcome mappedOutcome = finalResult.IsJackpot
                ? BlackjackRoundOutcome.PlayerBlackjack
                : (finalResult.IsWin
                    ? BlackjackRoundOutcome.PlayerWin
                    : (finalResult.IsPush ? BlackjackRoundOutcome.Push : BlackjackRoundOutcome.DealerWin));

            balanceManager.TryApplyRoundPayout(currentSpinRoundId, finalResult.CommittedBet, finalResult.TotalPayout, mappedOutcome);
        }

        if (finalResult.IsJackpot)
        {
            winStreakCount++;
            currentStatusBanner = $"JACKPOT 7-7-7! +${finalResult.TotalPayout:N0} (14x)!" + (winStreakCount >= 2 ? $" • STREAK x{winStreakCount}" : "");
        }
        else if (finalResult.IsWin)
        {
            winStreakCount++;
            currentStatusBanner = $"{finalResult.SummaryTitle} +${finalResult.TotalPayout:N0}!" + (winStreakCount >= 2 ? $" • STREAK x{winStreakCount}" : "");
        }
        else if (finalResult.IsPush)
        {
            currentStatusBanner = $"{finalResult.SummaryTitle} (+${finalResult.TotalPayout:N0})";
        }
        else
        {
            winStreakCount = 0;
            CasinoSoundEffects.PlayLossThud();
            currentStatusBanner = "NO MATCH - TRY AGAIN OR ADJUST BET!";
        }

        if (visuals != null)
        {
            visuals.SetWinStreak(winStreakCount);
            visuals.PlayWinCelebration(finalResult);
        }

        IsSpinning = false;
        RefreshAllVisualsAndButtons();
    }

    public void RefreshAllVisualsAndButtons()
    {
        decimal balance = balanceManager != null ? balanceManager.CurrentBalance : 0m;

        if (visuals != null)
        {
            visuals.RefreshDisplays(Engine, balance, currentStatusBanner);
        }

        bool busy = IsSpinning;
        bool canDecrease = !busy && Engine.CurrentBet > SlotMachineLogicEngine.MinBet;
        bool canIncrease = !busy && Engine.CurrentBet < SlotMachineLogicEngine.MaxBet;

        if (leverElement != null)
        {
            string prompt = busy
                ? "Spinning Reels..."
                : (balance >= Engine.CurrentBet
                    ? $"Pull Lever - Spin (${Engine.CurrentBet:N0})"
                    : $"Pull Lever (Need ${Engine.CurrentBet:N0} / Have ${balance:N0})");
            leverElement.SetElementEnabled(!busy, prompt, null);
        }

        if (spinButton != null)
        {
            string prompt = busy
                ? "Spinning Reels..."
                : (balance >= Engine.CurrentBet
                    ? $"Spin Reels (${Engine.CurrentBet:N0})"
                    : $"Spin (Lower Bet or Click MAX)");
            spinButton.SetElementEnabled(!busy, prompt, busy ? "..." : "SPIN");
        }

        if (betDecreaseButton != null)
        {
            betDecreaseButton.SetElementEnabled(canDecrease, "Decrease Bet (-)", "- BET");
        }

        if (betIncreaseButton != null)
        {
            betIncreaseButton.SetElementEnabled(canIncrease, "Increase Bet (+)", "+ BET");
        }

        if (betMinButton != null)
        {
            betMinButton.SetElementEnabled(!busy && Engine.CurrentBet != SlotMachineLogicEngine.MinBet, "Set Min Bet ($1)", "MIN\n$1");
        }

        if (betMaxButton != null)
        {
            decimal cap = (decimal)Mathf.Min((float)SlotMachineLogicEngine.MaxBet, Mathf.Floor((float)balance));
            string maxLabel = cap >= 1m ? $"Set Max Affordable Bet (${cap:N0})" : "Set Max Bet ($1-$10,000)";
            betMaxButton.SetElementEnabled(!busy, maxLabel, "MAX");
        }
    }
}
