using System;
using Game.Components;
using Game.Systems.Creatures;
using HarmonyLib;
using KL.Utils;

namespace ProstheticsAndroidsExpanded.Systems
{
    /// <summary>
    /// Androids created while the [L]Body01 textures were absent from the mod
    /// never received a Body LookPart: the Standard look generation skipped the
    /// body entry when its sprite could not be found, and that gap was then
    /// persisted. Save loading does not re-run look generation, so those
    /// beings stay invisible-bodied forever even after the textures were added.
    /// This patch detects Androids whose saved looks lack a Body part and
    /// injects the correct entry on load so the body renders again.
    /// </summary>
    [HarmonyPatch(typeof(BeingLooksComp), nameof(BeingLooksComp.SetLooks))]
    internal static class AndroidMissingBodyLookRepairPatch
    {
        private const string AndroidSpeciesId = "Androids";

        // Postfix on SetLooks(SpeciesLooksDef def, BeingLooks looks):
        // 'def' and 'looks' are already applied to __instance by the time we run,
        // so we read them back from the instance fields to avoid a name-collision
        // with the parameter 'looks' that shadows BeingLooks.
        private static void Postfix(BeingLooksComp __instance)
        {
            try
            {
                var being = __instance.Being;
                if (being?.Species?.Id != AndroidSpeciesId)
                {
                    return;
                }

                var looks = __instance.Looks;
                if (looks == null)
                {
                    return;
                }

                var bodyTypeDef = LookPartTypeDef.Body;
                if (bodyTypeDef == null)
                {
                    return;
                }

                // The body LookPart slot always exists after InitializeFor, but its
                // SpriteId is null when generation failed (e.g. the texture file was
                // absent). HasPart returns true in that case, so we must check the
                // sprite directly instead of relying on HasPart.
                var existingBodyPart = looks.Get(bodyTypeDef);
                if (existingBodyPart != null && existingBodyPart.SpriteId != null)
                {
                    return;
                }

                // BodyType was set during generation even though the sprite lookup
                // failed; it is our only clue about which variant to use.
                var bodyTypeChar = looks.BodyType;
                if (bodyTypeChar == '\0' || bodyTypeChar == ' ')
                {
                    return;
                }

                var looksId = __instance.LooksDef?.Id;
                if (string.IsNullOrEmpty(looksId) ||
                    looksId != AndroidSpeciesId)
                {
                    return;
                }

                var spriteId = string.Format(
                    "Beings/{0}/{1}/[{2}]{3}01",
                    bodyTypeDef.SpriteCategory,
                    looksId,
                    bodyTypeChar,
                    bodyTypeDef.VarTag);

                // Head shares the Skin colour source with Body; reuse its tint.
                var headPart = looks.Get(LookPartTypeDef.Head);
                var color = headPart != null
                    ? headPart.Color
                    : UnityEngine.Color.white;

                if (existingBodyPart != null)
                {
                    // The slot exists but has no sprite — just fill it in.
                    existingBodyPart.SpriteId = spriteId;
                    existingBodyPart.Color = color;
                }
                else
                {
                    // No slot at all (should not happen after InitializeFor, but be safe).
                    var newPart = new LookPart();
                    newPart.SetType(bodyTypeDef);
                    newPart.SpriteId = spriteId;
                    newPart.Index = 1;
                    newPart.Color = color;

                    var n = looks.NumParts;
                    var oldParts = looks.Parts;
                    if (oldParts == null || n >= oldParts.Length)
                    {
                        var extended = new LookPart[n + 4];
                        if (oldParts != null)
                        {
                            Array.Copy(oldParts, extended, n);
                        }
                        looks.Parts = extended;
                    }
                    looks.Parts[n] = newPart;
                    looks.NumParts = n + 1;
                    newPart.ResolvePostLoad();
                }

                looks.IsDirty = true;

                // SetLooks schedules a Rebuild after 1 frame via Clock.ExecuteAfterFramesForUI,
                // so we do not call Rebuild here — the scheduled one will pick up the fix.

                D.Log(
                    "PAE repaired missing Body look part for Android entity {0} (bodyType=[{1}], sprite={2})",
                    __instance.EntityId, bodyTypeChar, spriteId);
            }
            catch (Exception e)
            {
                // A repair failure must never break save loading.
                D.Err("PAE Android body look repair failed: {0}", e);
            }
        }
    }
}
