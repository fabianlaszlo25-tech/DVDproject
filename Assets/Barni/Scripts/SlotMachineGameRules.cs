using System;
using System.Collections.Generic;
using System.Text;

public enum SlotGameState
{
    Idle = 0,
    Spinning = 1,
    RoundOver = 2
}

public enum SlotSymbol
{
    Cherry = 0,
    Star = 1,
    Bell = 2,
    Bar = 3,
    Seven = 4
}

[Serializable]
public struct SlotSpinResult
{
    public SlotSymbol Reel0;
    public SlotSymbol Reel1;
    public SlotSymbol Reel2;
    public decimal CommittedBet;
    public int Multiplier;
    public decimal TotalPayout;
    public decimal NetDelta;
    public bool IsJackpot;
    public bool IsWin;
    public bool IsPush;
    public string SummaryTitle;
}

public class SlotMachineLogicEngine
{
    public const decimal MinBet = 1m;
    public const decimal MaxBet = 10000m;

    public static readonly decimal[] BetSteps =
    {
        1m, 5m, 10m, 25m, 50m, 100m, 250m, 500m, 1000m, 2500m, 5000m, 10000m
    };

    // 10 stops around the 3D cylinder reel drum (2 of each symbol -> uniform 20% probability per symbol)
    public static readonly SlotSymbol[] ReelStrip =
    {
        SlotSymbol.Seven,
        SlotSymbol.Cherry,
        SlotSymbol.Bar,
        SlotSymbol.Star,
        SlotSymbol.Bell,
        SlotSymbol.Seven,
        SlotSymbol.Star,
        SlotSymbol.Bar,
        SlotSymbol.Cherry,
        SlotSymbol.Bell
    };

    public SlotGameState State { get; private set; } = SlotGameState.Idle;
    public decimal CurrentBet { get; private set; } = 10m;
    public SlotSpinResult LastResult { get; private set; }
    public bool IsRoundResolved { get; private set; }

    private readonly Random rng;
    private SlotSymbol[] forcedNextOutcome;

    public SlotMachineLogicEngine(int? seed = null)
    {
        rng = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    public static string GetSymbolDisplayText(SlotSymbol symbol)
    {
        switch (symbol)
        {
            case SlotSymbol.Seven: return "7";
            case SlotSymbol.Bar: return "BAR";
            case SlotSymbol.Bell: return "BELL";
            case SlotSymbol.Star: return "STAR";
            case SlotSymbol.Cherry: return "CHERRY";
            default: return "?";
        }
    }

    public void SetBet(decimal amount)
    {
        decimal rounded = Math.Round(amount, 0, MidpointRounding.AwayFromZero);
        if (rounded < MinBet) rounded = MinBet;
        if (rounded > MaxBet) rounded = MaxBet;
        CurrentBet = rounded;
    }

    public void StepBetUp()
    {
        for (int i = 0; i < BetSteps.Length; i++)
        {
            if (BetSteps[i] > CurrentBet)
            {
                CurrentBet = BetSteps[i];
                return;
            }
        }
        CurrentBet = MaxBet;
    }

    public void StepBetDown()
    {
        for (int i = BetSteps.Length - 1; i >= 0; i--)
        {
            if (BetSteps[i] < CurrentBet)
            {
                CurrentBet = BetSteps[i];
                return;
            }
        }
        CurrentBet = MinBet;
    }

    public void SetBetMin()
    {
        CurrentBet = MinBet;
    }

    public void SetBetMaxAffordable(decimal availableBalance)
    {
        decimal cap = Math.Min(MaxBet, Math.Floor(availableBalance));
        if (cap < MinBet)
        {
            CurrentBet = MinBet;
            return;
        }

        decimal chosen = MinBet;
        bool exactOrStepFound = false;
        for (int i = BetSteps.Length - 1; i >= 0; i--)
        {
            if (BetSteps[i] <= cap)
            {
                chosen = BetSteps[i];
                exactOrStepFound = true;
                break;
            }
        }

        // If player's balance lies above the highest matching step below MaxBet (e.g. $4200),
        // allow betting full affordable whole dollars when between high steps.
        if (cap > chosen && cap < MaxBet && (!exactOrStepFound || CurrentBet == chosen))
        {
            chosen = cap;
        }

        CurrentBet = Math.Clamp(chosen, MinBet, MaxBet);
    }

    public bool CanSpin(decimal availableBalance)
    {
        return State != SlotGameState.Spinning &&
               CurrentBet >= MinBet &&
               CurrentBet <= MaxBet &&
               availableBalance >= CurrentBet;
    }

    public void SetForcedOutcomeForTesting(SlotSymbol r0, SlotSymbol r1, SlotSymbol r2)
    {
        forcedNextOutcome = new[] { r0, r1, r2 };
    }

    public static SlotSpinResult EvaluateSpin(SlotSymbol r0, SlotSymbol r1, SlotSymbol r2, decimal bet)
    {
        int mult = 0;
        bool jackpot = false;
        string title = "NO MATCH";

        if (r0 == r1 && r1 == r2)
        {
            switch (r0)
            {
                case SlotSymbol.Seven:
                    mult = 14;
                    jackpot = true;
                    title = "JACKPOT! 7-7-7 (14x)";
                    break;
                case SlotSymbol.Bar:
                    mult = 8;
                    title = "TRIPLE BAR! (8x)";
                    break;
                case SlotSymbol.Bell:
                    mult = 6;
                    title = "TRIPLE BELL! (6x)";
                    break;
                case SlotSymbol.Star:
                    mult = 4;
                    title = "TRIPLE STAR! (4x)";
                    break;
                case SlotSymbol.Cherry:
                    mult = 3;
                    title = "TRIPLE CHERRY! (3x)";
                    break;
            }
        }
        else
        {
            SlotSymbol? pairSymbol = null;
            if (r0 == r1 || r0 == r2) pairSymbol = r0;
            else if (r1 == r2) pairSymbol = r1;

            if (pairSymbol.HasValue)
            {
                if (pairSymbol.Value == SlotSymbol.Seven)
                {
                    mult = 2;
                    title = "DOUBLE 7! (2x)";
                }
                else if (pairSymbol.Value == SlotSymbol.Cherry)
                {
                    mult = 2;
                    title = "DOUBLE CHERRY! (2x)";
                }
                else
                {
                    mult = 1;
                    title = "PAIR - STAKE RETURNED (1x)";
                }
            }
        }

        decimal totalPayout = Math.Round(bet * mult, 2);
        decimal netDelta = Math.Round(totalPayout - bet, 2);

        return new SlotSpinResult
        {
            Reel0 = r0,
            Reel1 = r1,
            Reel2 = r2,
            CommittedBet = bet,
            Multiplier = mult,
            TotalPayout = totalPayout,
            NetDelta = netDelta,
            IsJackpot = jackpot,
            IsWin = mult > 1,
            IsPush = mult == 1,
            SummaryTitle = title
        };
    }

    public bool BeginSpin(decimal availableBalanceBeforeDeduction, out SlotSpinResult pendingResult)
    {
        if (!CanSpin(availableBalanceBeforeDeduction))
        {
            pendingResult = default;
            return false;
        }

        SlotSymbol s0, s1, s2;
        if (forcedNextOutcome != null && forcedNextOutcome.Length == 3)
        {
            s0 = forcedNextOutcome[0];
            s1 = forcedNextOutcome[1];
            s2 = forcedNextOutcome[2];
            forcedNextOutcome = null;
        }
        else
        {
            s0 = ReelStrip[rng.Next(0, ReelStrip.Length)];
            s1 = ReelStrip[rng.Next(0, ReelStrip.Length)];
            s2 = ReelStrip[rng.Next(0, ReelStrip.Length)];
        }

        pendingResult = EvaluateSpin(s0, s1, s2, CurrentBet);
        LastResult = pendingResult;
        IsRoundResolved = false;
        State = SlotGameState.Spinning;
        return true;
    }

    public SlotSpinResult FinalizeSpinAndResolve()
    {
        if (State != SlotGameState.Spinning || IsRoundResolved)
        {
            return LastResult;
        }

        IsRoundResolved = true;
        State = SlotGameState.RoundOver;
        return LastResult;
    }

    public static bool RunSelfTests(out string summary)
    {
        StringBuilder sb = new StringBuilder();
        bool allPassed = true;

        void AssertTest(bool condition, string name)
        {
            if (condition)
            {
                sb.AppendLine($"[PASS] {name}");
            }
            else
            {
                allPassed = false;
                sb.AppendLine($"[FAIL] {name}");
            }
        }

        SlotMachineLogicEngine engine = new SlotMachineLogicEngine(12345);

        // 1. Bet bounds $1..$10000 & stepping
        engine.SetBetMin();
        AssertTest(engine.CurrentBet == 1m, "Min bet is $1");
        engine.StepBetDown();
        AssertTest(engine.CurrentBet == 1m, "Stepping down at $1 clamps to $1");
        engine.SetBet(10000m);
        AssertTest(engine.CurrentBet == 10000m, "Max bet is $10,000");
        engine.StepBetUp();
        AssertTest(engine.CurrentBet == 10000m, "Stepping up at $10,000 clamps to $10,000");
        engine.SetBet(99999m);
        AssertTest(engine.CurrentBet == 10000m, "Arbitrary high bet clamps to $10,000");
        engine.SetBetMaxAffordable(25000m);
        AssertTest(engine.CurrentBet == 10000m, "Max affordable with $25,000 balance clamps to $10,000");

        // 2. Insufficient funds check
        engine.SetBet(500m);
        AssertTest(!engine.CanSpin(499m), "Rejects spin when balance < bet");
        AssertTest(engine.CanSpin(500m), "Allows spin when balance == bet");

        // 3. 14x Jackpot (7-7-7) on $10,000 bet
        engine.SetBet(10000m);
        engine.SetForcedOutcomeForTesting(SlotSymbol.Seven, SlotSymbol.Seven, SlotSymbol.Seven);
        bool started = engine.BeginSpin(10000m, out _);
        SlotSpinResult jpRes = engine.FinalizeSpinAndResolve();
        AssertTest(started && jpRes.IsJackpot && jpRes.Multiplier == 14 && jpRes.TotalPayout == 140000m && jpRes.NetDelta == 130000m,
            "7-7-7 pays 14x Jackpot ($140,000 return on $10,000 bet)");

        // 4. All other triple & pair payouts
        AssertTest(EvaluateSpin(SlotSymbol.Bar, SlotSymbol.Bar, SlotSymbol.Bar, 10m).TotalPayout == 80m, "BAR-BAR-BAR pays 8x");
        AssertTest(EvaluateSpin(SlotSymbol.Bell, SlotSymbol.Bell, SlotSymbol.Bell, 10m).TotalPayout == 60m, "BELL-BELL-BELL pays 6x");
        AssertTest(EvaluateSpin(SlotSymbol.Star, SlotSymbol.Star, SlotSymbol.Star, 10m).TotalPayout == 40m, "STAR-STAR-STAR pays 4x");
        AssertTest(EvaluateSpin(SlotSymbol.Cherry, SlotSymbol.Cherry, SlotSymbol.Cherry, 10m).TotalPayout == 30m, "CHRY-CHRY-CHRY pays 3x");
        AssertTest(EvaluateSpin(SlotSymbol.Seven, SlotSymbol.Bar, SlotSymbol.Seven, 10m).TotalPayout == 20m, "Pair of 7s pays 2x");
        AssertTest(EvaluateSpin(SlotSymbol.Cherry, SlotSymbol.Cherry, SlotSymbol.Bell, 10m).TotalPayout == 20m, "Pair of Cherries pays 2x");
        AssertTest(EvaluateSpin(SlotSymbol.Bell, SlotSymbol.Seven, SlotSymbol.Bell, 10m).TotalPayout == 10m, "Pair of Bells returns 1x stake");
        AssertTest(EvaluateSpin(SlotSymbol.Cherry, SlotSymbol.Bar, SlotSymbol.Seven, 10m).TotalPayout == 0m, "No match pays 0x");

        // 5. Double-resolve guard
        SlotSpinResult secondCall = engine.FinalizeSpinAndResolve();
        AssertTest(engine.IsRoundResolved && engine.State == SlotGameState.RoundOver && secondCall.TotalPayout == jpRes.TotalPayout,
            "FinalizeSpinAndResolve guards against duplicate resolution");

        summary = sb.ToString();
        return allPassed;
    }
}
