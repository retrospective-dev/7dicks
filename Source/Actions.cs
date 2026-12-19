using System.Globalization;
using System.Xml.Linq;
using Compat = CattsCraptasticModPack.Compat;
using WeaponProgress = CattsCraptasticModPack.WeaponProgress;
using UnityEngine;

// Global namespace on purpose: the game resolves XML class names like
// "AddWeaponXP, CattsCraptasticModPack" without a namespace.
/// <summary>
/// &lt;triggered_effect trigger="onSelfKilledOther" action="AddWeaponXP, CattsCraptasticModPack" [xp="25"]/&gt;
/// Without xp="" the amount is XpPerKill + victim max HP * XpPerVictimHealth (x BossXpMultiplier for bosses).
/// </summary>
public class MinEventActionAddWeaponXP : MinEventActionBase
{
    float fixedXp = -1f;

    public override void Execute(MinEventParams _params)
    {
        var player = _params.Self as EntityPlayerLocal;
        if (player == null) return;

        float amount = fixedXp;
        if (amount < 0f)
        {
            amount = CattsCraptasticModPack.Settings.XpPerKill;
            var victim = _params.Other;
            if (victim != null)
            {
                amount += victim.GetMaxHealth() * CattsCraptasticModPack.Settings.XpPerVictimHealth;
                if (Compat.EntityClassName(victim).StartsWith("ascBoss"))
                    amount *= CattsCraptasticModPack.Settings.BossXpMultiplier;
            }
        }
        WeaponProgress.AddXp(player, Mathf.RoundToInt(amount));
    }

    public override bool ParseXmlAttribute(XAttribute _attribute)
    {
        if (base.ParseXmlAttribute(_attribute)) return true;
        if (_attribute.Name.LocalName == "xp")
        {
            fixedXp = float.Parse(_attribute.Value, CultureInfo.InvariantCulture);
            return true;
        }
        return false;
    }
}

/// <summary>Alias: some builds resolve the action name without the MinEventAction prefix.</summary>
public class AddWeaponXP : MinEventActionAddWeaponXP { }

/// <summary>
/// Prestige Kit use action. Finds the first toolbelt weapon that is level 6 with full
/// XP, resets it to level 1 with +1 star, and consumes one kit. Kits are not used up
/// when no weapon is ready.
/// </summary>
public class ItemActionPrestigeKit : ItemAction
{
    public override void ExecuteAction(ItemActionData _actionData, bool _bReleased)
    {
        if (!_bReleased) return;
        if (Time.time - _actionData.lastUseTime < Delay) return;
        _actionData.lastUseTime = Time.time;

        var player = _actionData.invData.holdingEntity as EntityPlayerLocal;
        if (player == null) return;

        var inv = player.inventory;
        int slot = WeaponProgress.FindReadySlot(inv);
        if (slot < 0)
        {
            WeaponProgress.Tip(player, "No weapon in your toolbelt is ready to prestige (needs level 6 and full XP).");
            return;
        }

        var stack = inv.GetItem(slot);
        if (!WeaponProgress.Prestige(stack.itemValue)) return;
        Compat.RefreshInventory(inv, slot, stack);
        inv.DecHoldingItem(1);
        WeaponProgress.Tip(player,
            $"{WeaponProgress.Name(stack.itemValue)} prestiged to {CattsCraptasticModPack.Settings.StarGlyph}{WeaponProgress.Stars(stack.itemValue)}!");
    }
}

/// <summary>Alias for &lt;property name="Class" value="PrestigeKit, CattsCraptasticModPack"/&gt;.</summary>
public class PrestigeKit : ItemActionPrestigeKit { }
