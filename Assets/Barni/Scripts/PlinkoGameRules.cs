using System;

public enum PlinkoRiskLevel
{
    Low = 0,
    Medium = 1,
    High = 2
}

public struct PlinkoDropResult
{
    public bool IsValid;
    public decimal CommittedBet;
    public PlinkoRiskLevel RiskLevel;
    public bool[] WentRightSteps;
    public int LandingSlotIndex;
    public decimal Multiplier;
    public decimal TotalPayout;
    public decimal NetProfit;
    public bool IsBigWin;
    public string SummaryLabel;
}

public class PlinkoLogicEngine
{
    public const int RowCount = 8;
    public const int SlotCount = 9;
    public const decimal MinBet = 1m;
    public const decimal MaxBet = 10000m;

    private static readonly decimal[] BetSteps =
    {
        1m, 2m, 5m, 10m, 25m, 50m, 100m, 250m, 500m, 1000m, 2500m, 5000m, 10000m
    };

    private static readonly decimal[] LowMultipliers =
    {
        5.0m, 2.0m, 1.4m, 1.1m, 0.5m, 1.1m, 1.4m, 2.0m, 5.0m
    };

    private static readonly decimal[] MediumMultipliers =
    {
        13.0m, 3.0m, 1.3m, 0.7m, 0.4m, 0.7m, 1.3m, 3.0m, 13.0m
    };

    private static readonly decimal[] HighMultipliers =
    {
        29.0m, 4.0m, 1.5m, 0.3m, 0.2m, 0.3m, 1.5m, 4.0m, 29.0m
    };

    private readonly Random rng;

    public decimal CurrentBet { get; private set; } = 5m;
    public PlinkoRiskLevel RiskLevel { get; private set; } = PlinkoRiskLevel.Medium;
    public PlinkoDropResult LastResult { get; private set; }
    public bool HasLastResult { get; private set; }

    public PlinkoLogicEngine(int? seed = null)
    {
        rng = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    public static decimal[] GetMultipliers(PlinkoRiskLevel risk)
    {
        decimal[] source;
        switch (risk)
        {
            case PlinkoRiskLevel.Low:
                source = LowMultipliers;
                break;
            case PlinkoRiskLevel.High:
                source = HighMultipliers;
                break;
            default:
                source = MediumMultipliers;
                break;
        }

        decimal[] copy = new decimal[source.Length];
        Array.Copy(source, copy, source.Length);
        return copy;
    }

    public decimal[] GetCurrentMultipliers()
    {
        return GetMultipliers(RiskLevel);
    }

    public static string GetRiskLabel(PlinkoRiskLevel risk)
    {
        switch (risk)
        {
            case PlinkoRiskLevel.Low: return "LOW";
            case PlinkoRiskLevel.High: return "HIGH";
            default: return "MED";
        }
    }

    public PlinkoRiskLevel CycleRiskLevel()
    {
        RiskLevel = (PlinkoRiskLevel)(((int)RiskLevel + 1) % 3);
        return RiskLevel;
    }

    public decimal SetMinBet()
    {
        CurrentBet = MinBet;
        return CurrentBet;
    }

    public decimal SetMaxBet(decimal availableBalance)
    {
        decimal cap = Math.Min(MaxBet, Math.Floor(availableBalance));
        CurrentBet = cap >= MinBet ? cap : MinBet;
        return CurrentBet;
    }

    public decimal IncreaseBet(decimal availableBalance)
    {
        decimal cap = Math.Min(MaxBet, Math.Floor(availableBalance));
        if (cap < MinBet) cap = MaxBet;

        for (int i = 0; i < BetSteps.Length; i++)
        {
            if (BetSteps[i] > CurrentBet)
            {
                if (BetSteps[i] <= cap)
                {
                    CurrentBet = BetSteps[i];
                }
                else if (CurrentBet < cap)
                {
                    CurrentBet = cap;
                }
                return CurrentBet;
            }
        }

        CurrentBet = Math.Min(MaxBet, cap >= MinBet ? cap : MaxBet);
        return CurrentBet;
    }

    public decimal DecreaseBet()
    {
        for (int i = BetSteps.Length - 1; i >= 0; i--)
        {
            if (BetSteps[i] < CurrentBet)
            {
                CurrentBet = BetSteps[i];
                return CurrentBet;
            }
        }

        CurrentBet = MinBet;
        return CurrentBet;
    }

    public decimal ClampBetToBalance(decimal availableBalance)
    {
        if (CurrentBet < MinBet) CurrentBet = MinBet;
        if (CurrentBet > MaxBet) CurrentBet = MaxBet;

        decimal maxWhole = Math.Floor(availableBalance);
        if (maxWhole >= MinBet && CurrentBet > maxWhole)
        {
            CurrentBet = MinBet;
            for (int i = BetSteps.Length - 1; i >= 0; i--)
            {
                if (BetSteps[i] <= maxWhole)
                {
                    CurrentBet = BetSteps[i];
                    break;
                }
            }
        }
        return CurrentBet;
    }

    public bool BeginDrop(decimal availableBalance, out PlinkoDropResult result)
    {
        if (CurrentBet < MinBet || CurrentBet > MaxBet || availableBalance < CurrentBet)
        {
            result = default;
            return false;
        }

        bool[] steps = new bool[RowCount];
        for (int r = 0; r < RowCount; r++)
        {
            steps[r] = rng.Next(2) == 1;
        }

        result = EvaluateDeterministicDrop(CurrentBet, RiskLevel, steps);
        LastResult = result;
        HasLastResult = result.IsValid;
        return result.IsValid;
    }

    public PlinkoDropResult EvaluateDeterministicDrop(decimal bet, PlinkoRiskLevel risk, bool[] wentRightSteps)
    {
        if (bet < MinBet || bet > MaxBet || wentRightSteps == null || wentRightSteps.Length != RowCount)
        {
            return default;
        }

        int slotIndex = 0;
        bool[] stepsCopy = new bool[RowCount];
        for (int i = 0; i < RowCount; i++)
        {
            stepsCopy[i] = wentRightSteps[i];
            if (wentRightSteps[i])
            {
                slotIndex++;
            }
        }

        decimal[] table = GetMultipliers(risk);
        decimal mult = table[slotIndex];
        decimal payout = Math.Round(bet * mult, 2);
        decimal net = payout - bet;
        bool bigWin = mult >= 5.0m;

        string summary;
        if (bigWin)
        {
            summary = $"JACKPOT {mult:0.#}x! +${payout:0.00}";
        }
        else if (net > 0m)
        {
            summary = $"WIN {mult:0.#}x (+${net:0.00})";
        }
        else if (net == 0m)
        {
            summary = $"PUSH {mult:0.#}x (${payout:0.00})";
        }
        else
        {
            summary = $"LANDED {mult:0.#}x (RETURNED ${payout:0.00})";
        }

        return new PlinkoDropResult
        {
            IsValid = true,
            CommittedBet = bet,
            RiskLevel = risk,
            WentRightSteps = stepsCopy,
            LandingSlotIndex = slotIndex,
            Multiplier = mult,
            TotalPayout = payout,
            NetProfit = net,
            IsBigWin = bigWin,
            SummaryLabel = summary
        };
    }

    public static bool RunSelfTests(out string summary)
    {
        try
        {
            // 1. Check symmetry across all 3 risk levels
            foreach (PlinkoRiskLevel rl in new[] { PlinkoRiskLevel.Low, PlinkoRiskLevel.Medium, PlinkoRiskLevel.High })
            {
                decimal[] m = GetMultipliers(rl);
                if (m.Length != SlotCount)
                {
                    summary = $"Expected {SlotCount} slots for {rl}, got {m.Length}";
                    return false;
                }
                for (int i = 0; i < SlotCount / 2; i++)
                {
                    if (m[i] != m[SlotCount - 1 - i])
                    {
                        summary = $"Multiplier symmetry failed for {rl} at index {i}";
                        return false;
                    }
                }
            }

            // 2. Binomial extremes and payouts
            PlinkoLogicEngine eng = new PlinkoLogicEngine(seed: 12345);
            eng.CycleRiskLevel(); // Medium -> High
            if (eng.RiskLevel != PlinkoRiskLevel.High)
            {
                summary = "CycleRiskLevel failed to reach High";
                return false;
            }

            bool[] allLeft = new bool[RowCount];
            PlinkoDropResult rLeft = eng.EvaluateDeterministicDrop(10m, PlinkoRiskLevel.High, allLeft);
            if (!rLeft.IsValid || rLeft.LandingSlotIndex != 0 || rLeft.Multiplier != 29.0m || rLeft.TotalPayout != 290m || !rLeft.IsBigWin)
            {
                summary = $"All-left high risk test failed: slot={rLeft.LandingSlotIndex}, mult={rLeft.Multiplier}, payout={rLeft.TotalPayout}";
                return false;
            }

            bool[] allRight = { true, true, true, true, true, true, true, true };
            PlinkoDropResult rRight = eng.EvaluateDeterministicDrop(10m, PlinkoRiskLevel.Low, allRight);
            if (!rRight.IsValid || rRight.LandingSlotIndex != 8 || rRight.Multiplier != 5.0m || rRight.TotalPayout != 50m)
            {
                summary = $"All-right low risk test failed: slot={rRight.LandingSlotIndex}, payout={rRight.TotalPayout}";
                return false;
            }

            bool[] balanced = { true, false, true, false, true, false, true, false };
            PlinkoDropResult rMid = eng.EvaluateDeterministicDrop(100m, PlinkoRiskLevel.Medium, balanced);
            if (!rMid.IsValid || rMid.LandingSlotIndex != 4 || rMid.Multiplier != 0.4m || rMid.TotalPayout != 40m || rMid.NetProfit != -60m)
            {
                summary = $"Center slot test failed: slot={rMid.LandingSlotIndex}, payout={rMid.TotalPayout}";
                return false;
            }

            // 3. Bet limits and insufficient balance rejection
            eng.SetMaxBet(25000m);
            if (eng.CurrentBet != MaxBet)
            {
                summary = $"Max bet cap failed: {eng.CurrentBet}";
                return false;
            }
            if (eng.BeginDrop(500m, out _))
            {
                summary = "BeginDrop should reject bet exceeding balance";
                return false;
            }
            eng.ClampBetToBalance(300m);
            if (eng.CurrentBet != 250m)
            {
                summary = $"ClampBetToBalance failed: got {eng.CurrentBet}, expected 250";
                return false;
            }
            if (!eng.BeginDrop(300m, out PlinkoDropResult simDrop) || !simDrop.IsValid ||
                simDrop.LandingSlotIndex < 0 || simDrop.LandingSlotIndex >= SlotCount)
            {
                summary = "BeginDrop failed on valid stake";
                return false;
            }

            summary = "PlinkoLogicEngine self-tests passed (symmetry, edge/center payouts, bet clamp, drop bounds).";
            return true;
        }
        catch (Exception ex)
        {
            summary = "PlinkoLogicEngine self-test exception: " + ex.Message;
            return false;
        }
    }
}
