using UnityEngine;

[RequireComponent(typeof(InteractableObject))]
public class FoodPriceDisplay : MonoBehaviour
{
    public BarManager barManager;

    [Header("Food Configuration")]
    [Tooltip("Name of this food / eating method shown on hover.")]
    public string foodName = "Eat Food";
    [Tooltip("Base price of this food before inflation multiplier.")]
    public float basePrice = 10f;
    [Tooltip("Prompt displayed under the price. E.g. 'Hold to Eat'. Leave empty to omit.")]
    public string holdPrompt = "Hold to Eat";
    [Tooltip("Message displayed when clicked without enough money.")]
    public string notEnoughMoneyMessage = "Not enough money!";

    private InteractableObject interactable;
    private SurvivalAction survivalAction;
    private float denyMessageTimer = 0f;
    private string activeDenyMessage = null;

    private void Start()
    {
        interactable = GetComponent<InteractableObject>();
        survivalAction = GetComponent<SurvivalAction>();
        if (barManager == null) barManager = FindObjectOfType<BarManager>();

        if (survivalAction != null && survivalAction.actionType == SurvivalAction.ActionType.Eat)
        {
            if (basePrice > 0f)
            {
                survivalAction.baseFoodCost = basePrice;
            }
            else if (survivalAction.baseFoodCost > 0f)
            {
                basePrice = survivalAction.baseFoodCost;
            }

            if (!string.IsNullOrEmpty(survivalAction.foodName))
            {
                foodName = survivalAction.foodName;
            }
            else
            {
                survivalAction.foodName = foodName;
            }
        }
    }

    private double lastCachedCost = double.NaN;
    private string cachedFormattedCost = string.Empty;
    private int lastStateMode = -1;
    private string lastDenyText;
    private string lastHoldPrompt;

    private void Update()
    {
        if (interactable == null) return;

        double currentCost = GetCurrentCost();
        bool costChanged = currentCost != lastCachedCost;
        if (costChanged)
        {
            lastCachedCost = currentCost;
            cachedFormattedCost = CurrencyFormatter.Format(currentCost);
        }

        int stateMode;
        string msg = null;
        if (denyMessageTimer > 0f)
        {
            denyMessageTimer -= Time.unscaledDeltaTime;
            msg = !string.IsNullOrEmpty(activeDenyMessage) ? activeDenyMessage : notEnoughMoneyMessage;
            stateMode = 3;
        }
        else
        {
            activeDenyMessage = null;
            if (barManager != null && barManager.currentNeeds >= barManager.maxNeeds - 0.01f)
            {
                stateMode = 2;
            }
            else if (!string.IsNullOrEmpty(holdPrompt))
            {
                stateMode = 1;
            }
            else
            {
                stateMode = 0;
            }
        }

        bool dirty = costChanged || stateMode != lastStateMode
            || (stateMode == 3 && !string.Equals(msg, lastDenyText, System.StringComparison.Ordinal))
            || (stateMode == 1 && !string.Equals(holdPrompt, lastHoldPrompt, System.StringComparison.Ordinal));

        if (!dirty) return;

        lastStateMode = stateMode;
        if (stateMode == 3)
        {
            lastDenyText = msg;
            interactable.hoverText = $"{foodName} ({cachedFormattedCost})\n{msg}";
        }
        else if (stateMode == 2)
        {
            interactable.hoverText = $"{foodName} ({cachedFormattedCost})\n(Cannot Eat: Needs Full!)";
        }
        else if (stateMode == 1)
        {
            lastHoldPrompt = holdPrompt;
            interactable.hoverText = $"{foodName} ({cachedFormattedCost})\n({holdPrompt})";
        }
        else
        {
            interactable.hoverText = $"{foodName} ({cachedFormattedCost})";
        }
    }

    public double GetCurrentCost()
    {
        if (barManager != null)
        {
            return barManager.GetFoodCost(basePrice);
        }
        return (double)basePrice;
    }

    public void ShowNotEnoughMoneyFeedback(float duration = 1.2f)
    {
        activeDenyMessage = notEnoughMoneyMessage;
        denyMessageTimer = Mathf.Max(0.2f, duration);
    }

    public void ShowCustomFeedback(string message, float duration = 1.5f)
    {
        activeDenyMessage = message;
        denyMessageTimer = Mathf.Max(0.2f, duration);
    }
}
