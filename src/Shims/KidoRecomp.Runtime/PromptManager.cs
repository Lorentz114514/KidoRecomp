using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KidoRecomp.Runtime
{
    internal enum PromptSlotType
    {
        None = 0,
        Cross,
        Sphere,
        Square,
        Triangle,
        L1,
        L1White,
        R1,
        L2,
        R2,
        Options
    }

    public static class PromptManager
    {
        private struct TrackedImage
        {
            public Image Component;
            public PromptSlotType Slot;
            public bool IsMenuContext;
            public bool IsTutorialClosePrompt;
        }

        private static readonly List<TrackedImage> Tracked = new List<TrackedImage>(32);
        private static Sprite _origPsCross;
        private static Sprite _origPsSphere;

        private static PromptDeviceStyle _lastStyle = (PromptDeviceStyle)(-1);
        private static bool _lastSwap;
        private static float _nextRescanTime;
        private static bool _forceImmediateRescan = true;

        public static void NotifySceneChanged()
        {
            Tracked.Clear();
            _forceImmediateRescan = true;
            _lastStyle = (PromptDeviceStyle)(-1);
        }

        public static void RequestImmediateRefresh()
        {
            _forceImmediateRescan = true;
        }

        public static void UpdatePrompts()
        {
            PromptDeviceStyle style = HybridInput.EffectivePromptStyle;
            bool swap = RecompConfig.SwapConfirmCancel;
            float now = Time.unscaledTime;

            bool styleChanged = (style != _lastStyle) || (swap != _lastSwap);

            // Discover newly activated UI Image prompts on scene load, user interaction, or 4Hz light poll
            if (_forceImmediateRescan || now >= _nextRescanTime)
            {
                _forceImmediateRescan = false;
                _nextRescanTime = now + 0.25f;
                ScanActivePromptImages(style, swap);
                _lastStyle = style;
                _lastSwap = swap;
                return;
            }

            if (styleChanged)
            {
                ApplyToTrackedImages(style, swap);
                _lastStyle = style;
                _lastSwap = swap;
            }
        }

        private static void ScanActivePromptImages(PromptDeviceStyle style, bool swap)
        {
            Tracked.Clear();

            Image[] images = UnityEngine.Object.FindObjectsOfType<Image>();
            if (images == null) return;

            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img == null) continue;
                Sprite baseSprite = img.sprite;
                if (baseSprite == null) continue;

                PromptSlotType slot = ClassifySpriteName(baseSprite.name);
                if (slot == PromptSlotType.None) continue;

                if ((slot == PromptSlotType.Cross && baseSprite.name == "Btn_Cross") && _origPsCross == null) _origPsCross = baseSprite;
                if ((slot == PromptSlotType.Sphere && baseSprite.name == "Btn_Sphere") && _origPsSphere == null) _origPsSphere = baseSprite;

                bool isMenu = DetermineIsMenuContext(img.transform);
                bool isTutorialClose = !isMenu && string.Equals(img.gameObject.name, "CrossIcon", StringComparison.OrdinalIgnoreCase);

                TrackedImage ti = new TrackedImage
                {
                    Component = img,
                    Slot = slot,
                    IsMenuContext = isMenu,
                    IsTutorialClosePrompt = isTutorialClose
                };
                Tracked.Add(ti);

                Sprite target = ResolveOverrideSprite(slot, isMenu, isTutorialClose, style, swap);
                if (img.overrideSprite != target)
                {
                    img.overrideSprite = target;
                }
            }
        }

        private static void ApplyToTrackedImages(PromptDeviceStyle style, bool swap)
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                TrackedImage ti = Tracked[i];
                if (ti.Component == null)
                {
                    Tracked.RemoveAt(i);
                    continue;
                }

                Sprite target = ResolveOverrideSprite(ti.Slot, ti.IsMenuContext, ti.IsTutorialClosePrompt, style, swap);
                if (ti.Component.overrideSprite != target)
                {
                    ti.Component.overrideSprite = target;
                }
            }
        }

        private static PromptSlotType ClassifySpriteName(string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName)) return PromptSlotType.None;

            switch (spriteName)
            {
                case "Btn_Cross":
                case "Btn4": // KolorUI2 Cross (Confirm in SaveInfoPopUp)
                    return PromptSlotType.Cross;
                case "Btn_Sphere":
                case "Btn2": // KolorUI2 Circle (HUD Skill 3 / Cancel in SaveInfoPopUp)
                    return PromptSlotType.Sphere;
                case "Btn_Square":
                case "Btn3": // KolorUI2 Square
                    return PromptSlotType.Square;
                case "Btn_Triangle":
                case "Btn1": // KolorUI2 Triangle (HUD Skill 2)
                    return PromptSlotType.Triangle;
                case "Btn_L1":
                    return PromptSlotType.L1;
                case "Btn_L1White":
                    return PromptSlotType.L1White;
                case "Btn_R1":
                    return PromptSlotType.R1;
                case "BtnL2":
                    return PromptSlotType.L2;
                case "BtnR2":
                    return PromptSlotType.R2;
                case "PS4_Options":
                    return PromptSlotType.Options;
                default:
                    return PromptSlotType.None;
            }
        }

        private static bool DetermineIsMenuContext(Transform tr)
        {
            string scene = RuntimeBootstrap.CurrentSceneName ?? string.Empty;
            bool inGameplayStage = scene.StartsWith("Level_", StringComparison.OrdinalIgnoreCase);

            // Walk ancestor chain from leaf upward: Tutorial1..5 and HUD use real combat bindings;
            // Pause/Popup/Save/Skip/Menu panels use Menu navigation bindings.
            Transform cur = tr;
            for (int depth = 0; depth < 10 && cur != null; depth++)
            {
                string n = cur.name;
                if (!string.IsNullOrEmpty(n))
                {
                    if (ContainsIgnoreCase(n, "Tutorial") ||
                        ContainsIgnoreCase(n, "Hud") ||
                        ContainsIgnoreCase(n, "Btn_Skill") ||
                        ContainsIgnoreCase(n, "Action") ||
                        ContainsIgnoreCase(n, "Quick"))
                    {
                        return false;
                    }

                    if (ContainsIgnoreCase(n, "Popup") ||
                        ContainsIgnoreCase(n, "Pause") ||
                        ContainsIgnoreCase(n, "Menu") ||
                        ContainsIgnoreCase(n, "Save") ||
                        ContainsIgnoreCase(n, "Skip") ||
                        ContainsIgnoreCase(n, "Title") ||
                        ContainsIgnoreCase(n, "Option") ||
                        ContainsIgnoreCase(n, "Dead") ||
                        ContainsIgnoreCase(n, "Result") ||
                        ContainsIgnoreCase(n, "System") ||
                        ContainsIgnoreCase(n, "Select") ||
                        ContainsIgnoreCase(n, "CodeGear") ||
                        ContainsIgnoreCase(n, "Inven") ||
                        ContainsIgnoreCase(n, "Event"))
                    {
                        return true;
                    }
                }
                cur = cur.parent;
            }

            return !inGameplayStage;
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Sprite ResolveOverrideSprite(PromptSlotType slot, bool isMenu, bool isTutorialClosePrompt, PromptDeviceStyle style, bool swapConfirmCancel)
        {
            // Apply Confirm/Cancel slot swap in Menu UI for Controller styles (never on Tutorial close, which listens to IDX_CROSS)
            PromptSlotType effectiveSlot = slot;
            if (isMenu && swapConfirmCancel && style != PromptDeviceStyle.KeyboardMouse)
            {
                if (slot == PromptSlotType.Cross) effectiveSlot = PromptSlotType.Sphere;
                else if (slot == PromptSlotType.Sphere) effectiveSlot = PromptSlotType.Cross;
            }

            switch (style)
            {
                case PromptDeviceStyle.PlayStation:
                    if (effectiveSlot == slot) return null; // Native PS4 atlas sprite!
                    if (effectiveSlot == PromptSlotType.Cross) return _origPsCross;
                    if (effectiveSlot == PromptSlotType.Sphere) return _origPsSphere;
                    return null;

                case PromptDeviceStyle.Xbox:
                    return ResolveXboxSprite(effectiveSlot);

                case PromptDeviceStyle.Switch:
                    return ResolveSwitchSprite(effectiveSlot);

                case PromptDeviceStyle.KeyboardMouse:
                default:
                    if (isTutorialClosePrompt && slot == PromptSlotType.Cross)
                    {
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.Return, wideSlot2x1: false);
                    }
                    return ResolveKeyboardMouseSprite(slot, isMenu);
            }
        }

        private static Sprite ResolveXboxSprite(PromptSlotType slot)
        {
            switch (slot)
            {
                case PromptSlotType.Cross:
                    return PromptSpriteGenerator.GetXboxFace('A', new Color32(38, 176, 68, 255));
                case PromptSlotType.Sphere:
                    return PromptSpriteGenerator.GetXboxFace('B', new Color32(220, 52, 56, 255));
                case PromptSlotType.Square:
                    return PromptSpriteGenerator.GetXboxFace('X', new Color32(30, 136, 229, 255));
                case PromptSlotType.Triangle:
                    return PromptSpriteGenerator.GetXboxFace('Y', new Color32(238, 162, 24, 255));
                case PromptSlotType.L1:
                    return PromptSpriteGenerator.GetShoulderPill("LB", lightTheme: false);
                case PromptSlotType.L1White:
                    return PromptSpriteGenerator.GetShoulderPill("LB", lightTheme: true);
                case PromptSlotType.R1:
                    return PromptSpriteGenerator.GetShoulderPill("RB", lightTheme: false);
                case PromptSlotType.L2:
                    return PromptSpriteGenerator.GetShoulderPill("LT", lightTheme: false);
                case PromptSlotType.R2:
                    return PromptSpriteGenerator.GetShoulderPill("RT", lightTheme: false);
                case PromptSlotType.Options:
                    return PromptSpriteGenerator.GetControllerMenuIcon(isSwitchPlus: false);
                default:
                    return null;
            }
        }

        private static Sprite ResolveSwitchSprite(PromptSlotType slot)
        {
            // Matches physical Switch Pro button positions (Bottom = B, Right = A, Left = Y, Top = X)
            switch (slot)
            {
                case PromptSlotType.Cross:
                    return PromptSpriteGenerator.GetSwitchFace('B');
                case PromptSlotType.Sphere:
                    return PromptSpriteGenerator.GetSwitchFace('A');
                case PromptSlotType.Square:
                    return PromptSpriteGenerator.GetSwitchFace('Y');
                case PromptSlotType.Triangle:
                    return PromptSpriteGenerator.GetSwitchFace('X');
                case PromptSlotType.L1:
                    return PromptSpriteGenerator.GetShoulderPill("L", lightTheme: false);
                case PromptSlotType.L1White:
                    return PromptSpriteGenerator.GetShoulderPill("L", lightTheme: true);
                case PromptSlotType.R1:
                    return PromptSpriteGenerator.GetShoulderPill("R", lightTheme: false);
                case PromptSlotType.L2:
                    return PromptSpriteGenerator.GetShoulderPill("ZL", lightTheme: false);
                case PromptSlotType.R2:
                    return PromptSpriteGenerator.GetShoulderPill("ZR", lightTheme: false);
                case PromptSlotType.Options:
                    return PromptSpriteGenerator.GetControllerMenuIcon(isSwitchPlus: true);
                default:
                    return null;
            }
        }

        private static Sprite ResolveKeyboardMouseSprite(PromptSlotType slot, bool isMenu)
        {
            if (isMenu)
            {
                switch (slot)
                {
                    case PromptSlotType.Cross:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.Return, wideSlot2x1: false);
                    case PromptSlotType.Sphere:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.Escape, wideSlot2x1: false);
                    case PromptSlotType.Triangle:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.F, wideSlot2x1: false);
                    case PromptSlotType.Square:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Skill1Keys, KeyCode.Alpha1), wideSlot2x1: false);
                    case PromptSlotType.L1:
                    case PromptSlotType.L1White:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.Q, wideSlot2x1: true);
                    case PromptSlotType.R1:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.E, wideSlot2x1: true);
                    case PromptSlotType.L2:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Weapon1Keys, KeyCode.Q), wideSlot2x1: true);
                    case PromptSlotType.R2:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Weapon2Keys, KeyCode.E), wideSlot2x1: true);
                    case PromptSlotType.Options:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.Escape, wideSlot2x1: false);
                    default:
                        return null;
                }
            }
            else
            {
                // Active 3D Combat HUD & Tutorials: dynamically reflect user's configured bindings!
                switch (slot)
                {
                    case PromptSlotType.Cross:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.AttackKeys, KeyCode.Mouse0), wideSlot2x1: false);
                    case PromptSlotType.Square:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Skill1Keys, KeyCode.Alpha1), wideSlot2x1: false);
                    case PromptSlotType.Triangle:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Skill2Keys, KeyCode.Alpha2), wideSlot2x1: false);
                    case PromptSlotType.Sphere:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Skill3Keys, KeyCode.Alpha3), wideSlot2x1: false);
                    case PromptSlotType.L1:
                    case PromptSlotType.L1White:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Skill4Keys, KeyCode.Alpha4), wideSlot2x1: true);
                    case PromptSlotType.R1:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.DashKeys, KeyCode.Space), wideSlot2x1: true);
                    case PromptSlotType.L2:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Weapon1Keys, KeyCode.Q), wideSlot2x1: true);
                    case PromptSlotType.R2:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(FirstKey(RecompConfig.Weapon2Keys, KeyCode.E), wideSlot2x1: true);
                    case PromptSlotType.Options:
                        return PromptSpriteGenerator.GetKeyboardKeySprite(KeyCode.Escape, wideSlot2x1: false);
                    default:
                        return null;
                }
            }
        }

        private static KeyCode FirstKey(KeyCode[] keys, KeyCode fallback)
        {
            return (keys != null && keys.Length > 0) ? keys[0] : fallback;
        }
    }
}
