using System;

namespace CattsCraptasticModPack
{
    /// <summary>
    /// Weapon XP and prestige, stored on the item itself (ItemValue metadata) so it
    /// survives trading, dropping and saving.
    ///
    ///   level  = vanilla quality 1..6, raised by XP
    ///   stars  = prestige count
    ///   effective level = level + stars * LevelsPerStar
    ///
    /// A 1-star weapon at level 1 therefore has effective level 6 (stats of a
    /// quality-6 weapon); every level after that adds BonusPerEffectiveLevel.
    /// </summary>
    public static class WeaponProgress
    {
        public const string KeyXp = "ascWpnXP";
        public const string KeyStars = "ascWpnStars";

        static FastTags<TagGroup.Global> weaponTags;
        static bool tagsParsed;

        public static bool IsWeapon(ItemValue iv)
        {
            if (iv == null || iv.IsEmpty() || iv.ItemClass == null || Compat.GetQuality(iv) <= 0)
                return false;
            if (!tagsParsed)
            {
                weaponTags = FastTags<TagGroup.Global>.Parse(Settings.WeaponTags);
                tagsParsed = true;
            }
            return iv.ItemClass.HasAnyTags(weaponTags);
        }

        public static int Stars(ItemValue iv) => Compat.GetInt(iv, KeyStars);
        public static int Xp(ItemValue iv) => Compat.GetInt(iv, KeyXp);

        public static int EffectiveLevel(ItemValue iv, int quality, int stars) =>
            quality + stars * Settings.LevelsPerStar;

        public static int XpNeeded(int level, int stars) =>
            (int)Math.Round(Settings.BaseXpPerLevel * Math.Pow(Math.Max(1, level), Settings.LevelXpExponent)
                            * (1f + Settings.StarXpScale * stars));

        public static bool ReadyToPrestige(ItemValue iv)
        {
            if (!IsWeapon(iv)) return false;
            int stars = Stars(iv);
            return stars < Settings.MaxStars
                   && Compat.GetQuality(iv) >= Settings.MaxQuality
                   && Xp(iv) >= XpNeeded(Settings.MaxQuality, stars);
        }

        /// <summary>Adds XP to the weapon in the player's hand, levelling it up as needed.</summary>
        public static void AddXp(EntityPlayerLocal player, int amount)
        {
            if (player == null || amount <= 0) return;
            var inv = player.inventory;
            int slot = inv.holdingItemIdx;
            ItemStack stack = inv.GetItem(slot);
            ItemValue iv = stack?.itemValue;
            if (!IsWeapon(iv)) return;

            bool wasReady = ReadyToPrestige(iv);
            int stars = Stars(iv);
            int q = Compat.GetQuality(iv);
            int startQ = q;
            int xp = Xp(iv) + (int)(amount * Settings.XpMultiplier);

            while (q < Settings.MaxQuality && xp >= XpNeeded(q, stars))
            {
                xp -= XpNeeded(q, stars);
                q++;
            }
            if (q >= Settings.MaxQuality)
                xp = Math.Min(xp, XpNeeded(Settings.MaxQuality, stars)); // bank only up to "ready"

            Compat.SetInt(iv, KeyXp, xp);
            if (q != startQ)
            {
                Compat.SetQuality(iv, q);
                Compat.RefreshInventory(inv, slot, stack);
                Tip(player, $"{Name(iv)} reached level {q}!");
            }
            if (!wasReady && ReadyToPrestige(iv))
                Tip(player, $"{Name(iv)} is ready to prestige. Use a Weapon Prestige Kit.");
        }

        /// <summary>Level 6 + full XP  ->  level 1, +1 star, XP reset.</summary>
        public static bool Prestige(ItemValue iv)
        {
            if (!ReadyToPrestige(iv)) return false;
            Compat.SetInt(iv, KeyStars, Stars(iv) + 1);
            Compat.SetInt(iv, KeyXp, 0);
            Compat.SetQuality(iv, 1);
            return true;
        }

        /// <summary>First toolbelt slot holding a weapon that can prestige, or -1.</summary>
        public static int FindReadySlot(Inventory inv)
        {
            // Toolbelt slots; GetItem throws past the end on some builds, so stop there.
            for (int i = 0; i < 20; i++)
            {
                ItemStack stack;
                try { stack = inv.GetItem(i); }
                catch { break; }
                if (i != inv.holdingItemIdx && ReadyToPrestige(stack?.itemValue))
                    return i;
            }
            return -1;
        }

        /// <summary>" ★3  Lv2  120/400 XP" suffix for item names.</summary>
        public static string Describe(ItemValue iv)
        {
            if (!IsWeapon(iv)) return "";
            int stars = Stars(iv), q = Compat.GetQuality(iv), xp = Xp(iv);
            string s = "";
            if (stars > 0)
                s += $" [{Settings.StarColor}]{Settings.StarGlyph}{(stars > 1 ? stars.ToString() : "")}[-]";
            s += ReadyToPrestige(iv) ? " (PRESTIGE READY)" : $" ({xp}/{XpNeeded(q, stars)} XP)";
            return s;
        }

        public static string Name(ItemValue iv)
        {
            try { return iv.ItemClass.GetLocalizedItemName(); }
            catch { return iv.ItemClass.GetItemName(); }
        }

        public static void Tip(EntityPlayerLocal player, string text)
        {
            try { GameManager.ShowTooltip(player, text); }
            catch { Log.Out("[Catts] " + text); }
        }
    }
}
