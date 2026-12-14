using System.Collections;
using UnityEngine;

public class PlinkoGameController : MonoBehaviour
{
    [Header("Core References")]
    public BlackjackBalanceManager balanceManager;
    public PlinkoVisuals visuals;
    public GridCrawlerController playerController;

    [Header("Gameplay Limits")]
    public int maxConcurrentBalls = 16;

    [Header("Readability Clarity Override (Standing In Front Of Plinko)")]
    public bool enableCleanViewWhenFacingMachine = true;
    public float cleanViewMaxDistance = 2.45f;
    public float cleanViewMaxAngle = 52f;

    [Header("Interactive Controls")]
    public PlinkoInteractiveElement betMinButton;
    public PlinkoInteractiveElement betDecreaseButton;
    public PlinkoInteractiveElement betIncreaseButton;
    public PlinkoInteractiveElement betMaxButton;
    public PlinkoInteractiveElement riskButton;
    public PlinkoInteractiveElement dropButton;

    public PlinkoLogicEngine Engine { get; private set; }
    public int ActiveBallCount => activeBallCount;
    public bool IsDropping => activeBallCount > 0;

    private int activeBallCount;
    private int currentDropRoundId = 300000;
    private string currentStatusBanner = "SET BET & RISK - CLICK DROP BALL";
    private bool hasRequestedCleanView;

    private void Awake()
    {
        Engine = new PlinkoLogicEngine();
        if (!PlinkoLogicEngine.RunSelfTests(out string testSummary))
        {
            Debug.LogWarning("[Plinko] Self-test warning:\n" + testSummary);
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
            if (bal >= 1m)
            {
                Engine.ClampBetToBalance(bal);
            }
        }

        if (visuals != null)
        {
            visuals.BuildBoardElementsIfNeeded();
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
            Vector3 plinkoFlat = new Vector3(transform.position.x, 0f, transform.position.z);
            Vector3 toMachine = plinkoFlat - playerFlat;
            float flatDist = toMachine.magnitude;
            if (flatDist <= cleanViewMaxDistance && flatDist > 0.001f)
            {
                Vector3 playerFwdFlat = new Vector3(playerController.transform.forward.x, 0f, playerController.transform.forward.z).normalized;
                float angle = Vector3.Angle(playerFwdFlat, toMachine.normalized);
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
        activeBallCount = 0;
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
            visuals = GetComponent<PlinkoVisuals>();
            if (visuals == null) visuals = gameObject.AddComponent<PlinkoVisuals>();
        }

        PlinkoInteractiveElement[] all = GetComponentsInChildren<PlinkoInteractiveElement>(true);
        for (int i = 0; i < all.Length; i++)
        {
            PlinkoInteractiveElement elem = all[i];
            if (elem == null) continue;
            elem.gameController = this;

            switch (elem.actionType)
            {
                case PlinkoInteractiveElement.PlinkoActionType.BetMin:
                    if (betMinButton == null) betMinButton = elem;
                    break;
                case PlinkoInteractiveElement.PlinkoActionType.BetDecrease:
                    if (betDecreaseButton == null) betDecreaseButton = elem;
                    break;
                case PlinkoInteractiveElement.PlinkoActionType.BetIncrease:
                    if (betIncreaseButton == null) betIncreaseButton = elem;
                    break;
                case PlinkoInteractiveElement.PlinkoActionType.BetMax:
                    if (betMaxButton == null) betMaxButton = elem;
                    break;
                case PlinkoInteractiveElement.PlinkoActionType.CycleRisk:
                    if (riskButton == null) riskButton = elem;
                    break;
                case PlinkoInteractiveElement.PlinkoActionType.DropBall:
                    if (dropButton == null) dropButton = elem;
                    break;
            }
        }
    }

    public void OnInteractiveElementClicked(PlinkoInteractiveElement element)
    {
        if (element == null) return;

        decimal balance = balanceManager != null ? balanceManager.CurrentBalance : 0m;

        switch (element.actionType)
        {
            case PlinkoInteractiveElement.PlinkoActionType.BetMin:
                CasinoSoundEffects.PlayButtonClick();
                Engine.SetMinBet();
                currentStatusBanner = $"BET SET TO ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case PlinkoInteractiveElement.PlinkoActionType.BetDecrease:
                CasinoSoundEffects.PlayButtonClick();
                Engine.DecreaseBet();
                currentStatusBanner = $"BET SET TO ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case PlinkoInteractiveElement.PlinkoActionType.BetIncrease:
                CasinoSoundEffects.PlayButtonClick();
                Engine.IncreaseBet(balance);
                currentStatusBanner = $"BET SET TO ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case PlinkoInteractiveElement.PlinkoActionType.BetMax:
                CasinoSoundEffects.PlayButtonClick();
                Engine.SetMaxBet(balance);
                currentStatusBanner = $"MAX BET: ${Engine.CurrentBet:N0}";
                RefreshAllVisualsAndButtons();
                break;

            case PlinkoInteractiveElement.PlinkoActionType.CycleRisk:
                if (activeBallCount > 0)
                {
                    CasinoSoundEffects.PlayErrorTap();
                    currentStatusBanner = "WAIT FOR BALLS TO LAND TO CHANGE RISK";
                    RefreshAllVisualsAndButtons();
                    return;
                }
                CasinoSoundEffects.PlayButtonClick();
                PlinkoRiskLevel newRisk = Engine.CycleRiskLevel();
                currentStatusBanner = $"RISK LEVEL: {PlinkoLogicEngine.GetRiskLabel(newRisk)}";
                RefreshAllVisualsAndButtons();
                break;

            case PlinkoInteractiveElement.PlinkoActionType.DropBall:
                CasinoSoundEffects.PlayButtonClick();
                TryStartDrop();
                break;
        }
    }

    private void TryStartDrop()
    {
        if (activeBallCount >= maxConcurrentBalls || balanceManager == null) return;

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

        if (!Engine.BeginDrop(balance, out PlinkoDropResult pendingResult))
        {
            balanceManager.RefundStagedBet(stake);
            RefreshAllVisualsAndButtons();
            return;
        }

        activeBallCount++;
        StartCoroutine(DropSequenceRoutine(pendingResult));
    }

    private IEnumerator DropSequenceRoutine(PlinkoDropResult result)
    {
        currentStatusBanner = activeBallCount > 1
            ? $"DROPPING x{activeBallCount} BALLS (${result.CommittedBet:N0})..."
            : $"DROPPING ${result.CommittedBet:N0} ({PlinkoLogicEngine.GetRiskLabel(result.RiskLevel)})...";
        RefreshAllVisualsAndButtons();

        bool resolved = false;
        if (visuals != null)
        {
            yield return visuals.AnimateBallDropRoutine(
                result,
                rowIndex => CasinoSoundEffects.PlayPlinkoPegHit(rowIndex, PlinkoLogicEngine.RowCount),
                () =>
                {
                    ResolveDropPayout(result);
                    resolved = true;
                });
        }

        if (!resolved)
        {
            ResolveDropPayout(result);
        }

        activeBallCount = Mathf.Max(0, activeBallCount - 1);
        if (activeBallCount == 0 && balanceManager != null && balanceManager.CurrentBalance >= 1m)
        {
            Engine.ClampBetToBalance(balanceManager.CurrentBalance);
        }
        RefreshAllVisualsAndButtons();
    }

    private void ResolveDropPayout(PlinkoDropResult result)
    {
        if (balanceManager != null)
        {
            BlackjackRoundOutcome mappedOutcome;
            if (result.NetProfit > 0m)
            {
                mappedOutcome = BlackjackRoundOutcome.PlayerWin;
            }
            else if (result.NetProfit == 0m)
            {
                mappedOutcome = BlackjackRoundOutcome.Push;
            }
            else
            {
                mappedOutcome = BlackjackRoundOutcome.DealerWin;
            }

            int roundId = ++currentDropRoundId;
            balanceManager.TryApplyRoundPayout(roundId, result.CommittedBet, result.TotalPayout, mappedOutcome);
        }

        if (result.IsBigWin)
        {
            CasinoSoundEffects.PlayJackpotFanfare();
        }
        else if (result.NetProfit > 0m)
        {
            CasinoSoundEffects.PlayWinChime();
            CasinoSoundEffects.PlayCoinJingle();
        }
        else if (result.NetProfit < 0m)
        {
            CasinoSoundEffects.PlayLossThud();
        }

        currentStatusBanner = result.SummaryLabel;
        RefreshAllVisualsAndButtons();
    }

    private void RefreshAllVisualsAndButtons()
    {
        decimal balance = balanceManager != null ? balanceManager.CurrentBalance : 0m;
        if (visuals != null)
        {
            visuals.RefreshDisplays(Engine, balance, currentStatusBanner);
        }

        if (betMinButton != null)
        {
            betMinButton.SetElementEnabled(true, "Set Min Bet ($1)");
        }
        if (betDecreaseButton != null)
        {
            betDecreaseButton.SetElementEnabled(Engine.CurrentBet > PlinkoLogicEngine.MinBet, "Decrease Bet (-)");
        }
        if (betIncreaseButton != null)
        {
            betIncreaseButton.SetElementEnabled(Engine.CurrentBet < PlinkoLogicEngine.MaxBet, "Increase Bet (+)");
        }
        if (betMaxButton != null)
        {
            betMaxButton.SetElementEnabled(true, "Set Max Bet ($10,000 cap)");
        }
        if (riskButton != null)
        {
            bool canChangeRisk = activeBallCount == 0;
            string riskLbl = $"RISK\n{PlinkoLogicEngine.GetRiskLabel(Engine.RiskLevel)}";
            string riskPrompt = canChangeRisk
                ? "Cycle Plinko Risk (LOW / MED / HIGH)"
                : "Wait for balls to land to change Risk";
            riskButton.SetElementEnabled(canChangeRisk, riskPrompt, riskLbl);
        }
        if (dropButton != null)
        {
            bool underCap = activeBallCount < maxConcurrentBalls;
            bool hasFunds = balance >= 1m && Engine.CurrentBet <= balance;
            string dropPrompt;
            if (!underCap)
            {
                dropPrompt = $"Max {maxConcurrentBalls} Balls Active";
            }
            else if (!hasFunds)
            {
                dropPrompt = "Out of Funds / Lower Bet";
            }
            else if (activeBallCount > 0)
            {
                dropPrompt = $"Drop Another Ball (${Engine.CurrentBet:N0}) [{activeBallCount} active]";
            }
            else
            {
                dropPrompt = $"Drop Plinko Ball (${Engine.CurrentBet:N0})";
            }
            dropButton.SetElementEnabled(underCap, dropPrompt);
        }
    }
}
