using UnityEngine;

public class UpgradeTrigger : MonoBehaviour
{
    [Tooltip("0 for Pile, 1 for Player, 2 for Remote (matching the UpgradeManager list)")]
    public int pathIndex;

    [Tooltip("When enabled, opens the zoom-in menu directly for categoryOverride instead of relying on pathIndex.")]
    public bool useCategoryOverride = false;
    public UpgradeCategory categoryOverride = UpgradeCategory.SpeedMultiplier;

    [Tooltip("Drag the WorldSpaceUpgradeMenu component here (auto-resolved if empty).")]
    public WorldSpaceUpgradeMenu targetMenu;

    void Start()
    {
        UpgradeCategory cat = ResolveCategory();
        InteractableObject io = GetComponent<InteractableObject>();
        if (io != null)
        {
            if (cat == UpgradeCategory.SpeedMultiplier)
                io.hoverText = "DVD Player Upgrades";
            else if (cat == UpgradeCategory.MoneyMultiplier)
                io.hoverText = "DVD Disc Upgrades";
            else if (cat == UpgradeCategory.RemoteUpgrade)
                io.hoverText = "Remote Upgrades";
        }
    }

    public UpgradeCategory ResolveCategory()
    {
        if (useCategoryOverride) return categoryOverride;

        string lower = gameObject.name.ToLowerInvariant();
        if (lower.Contains("remote")) return UpgradeCategory.RemoteUpgrade;
        if (lower.Contains("dvds") && !lower.Contains("player")) return UpgradeCategory.MoneyMultiplier;
        if (lower.Contains("player")) return UpgradeCategory.SpeedMultiplier;

        if (UpgradeManager.Instance != null &&
            UpgradeManager.Instance.upgradePaths != null &&
            pathIndex >= 0 && pathIndex < UpgradeManager.Instance.upgradePaths.Count &&
            UpgradeManager.Instance.upgradePaths[pathIndex] != null)
        {
            return UpgradeManager.Instance.upgradePaths[pathIndex].category;
        }

        return pathIndex == 0 ? UpgradeCategory.SpeedMultiplier
            : (pathIndex == 2 ? UpgradeCategory.RemoteUpgrade : UpgradeCategory.MoneyMultiplier);
    }

    // Call this exact method from your existing interaction system's UnityEvent
    public void OpenUpgradeMenu()
    {
        WorldSpaceUpgradeMenu menu = (targetMenu != null && targetMenu.gameObject.activeInHierarchy)
            ? targetMenu
            : WorldSpaceUpgradeMenu.FindBestMenuInstance();

        if (menu == null || menu.IsMenuOpen) return;
        menu.OpenMenuForCategory(ResolveCategory(), transform);
    }

    public void TriggerUpgradeMenu()
    {
        OpenUpgradeMenu();
    }
}
