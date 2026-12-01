namespace KidoRecomp.Runtime
{
    internal static class TrainerI18n
    {
        public static string GetFontFace(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese:
                case TrainerLanguage.TraditionalChinese:
                    return "Microsoft YaHei UI";
                case TrainerLanguage.Japanese:
                    return "Yu Gothic UI";
                case TrainerLanguage.Korean:
                    return "Malgun Gothic";
                case TrainerLanguage.English:
                default:
                    return "Segoe UI";
            }
        }

        public static string GetLangButtonTag(TrainerLanguage mode, TrainerLanguage effective)
        {
            if (mode == TrainerLanguage.Auto)
            {
                switch (effective)
                {
                    case TrainerLanguage.SimplifiedChinese: return "语言: 自动(简)";
                    case TrainerLanguage.TraditionalChinese: return "語言: 自動(繁)";
                    case TrainerLanguage.Japanese: return "言語: 自動(JP)";
                    case TrainerLanguage.Korean: return "언어: 자동(KR)";
                    default: return "Lang: Auto(EN)";
                }
            }
            switch (mode)
            {
                case TrainerLanguage.SimplifiedChinese: return "语言: 简体中文";
                case TrainerLanguage.TraditionalChinese: return "語言: 繁體中文";
                case TrainerLanguage.Japanese: return "言語: 日本語";
                case TrainerLanguage.Korean: return "언어: 한국어";
                default: return "Lang: English";
            }
        }

        public static string GetHeaderTitle(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return "KIDO 内置修改器  TRAINER";
                case TrainerLanguage.TraditionalChinese: return "KIDO 內置修改器  TRAINER";
                case TrainerLanguage.Japanese: return "KIDO 内蔵トレーナー  TRAINER";
                case TrainerLanguage.Korean: return "KIDO 내장 트레이너  TRAINER";
                default: return "KIDO IN-GAME TRAINER";
            }
        }

        public static string GetHeaderSubtitle(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return "F1 呼出/隐藏  ·  支持鼠标点击与方向键操作";
                case TrainerLanguage.TraditionalChinese: return "F1 呼出/隱藏  ·  支援滑鼠點擊與方向鍵操作";
                case TrainerLanguage.Japanese: return "F1 表示/非表示  ·  マウス＆十字キー操作対応";
                case TrainerLanguage.Korean: return "F1 열기/닫기  ·  마우스 클릭 및 방향키 조작 지원";
                default: return "F1 Show/Hide  ·  Mouse Click & Arrow Keys Supported";
            }
        }

        public static string GetFooterHint(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return "提示：面板隐藏时也可直接按 F2~F9 快捷开关  |  Shift+F8 直接满金币";
                case TrainerLanguage.TraditionalChinese: return "提示：面板隱藏時也可直接按 F2~F9 快捷開關  |  Shift+F8 直接滿金幣";
                case TrainerLanguage.Japanese: return "ヒント：非表示中も F2〜F9 で即時切替可能  |  Shift+F8 でコイン最大";
                case TrainerLanguage.Korean: return "팁: 창을 닫은 상태에서도 F2~F9 단축키 사용 가능  |  Shift+F8 최대 코인";
                default: return "Tip: F2–F9 hotkeys work anytime  |  Shift+F8 = Max 999,999 Coins";
            }
        }

        public static string GetTogglePillText(TrainerLanguage lang, bool isOn)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return isOn ? "已开启 ON" : "已关闭 OFF";
                case TrainerLanguage.TraditionalChinese: return isOn ? "已開啟 ON" : "已關閉 OFF";
                case TrainerLanguage.Japanese: return isOn ? "有効 ON" : "無効 OFF";
                case TrainerLanguage.Korean: return isOn ? "켜짐 ON" : "꺼짐 OFF";
                default: return isOn ? "ON" : "OFF";
            }
        }

        public static string GetMaxCoinsBtn(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return "满金币";
                case TrainerLanguage.TraditionalChinese: return "滿金幣";
                case TrainerLanguage.Japanese: return "最大";
                case TrainerLanguage.Korean: return "최대치";
                default: return "MAX";
            }
        }

        public static string GetMaxGearsBtn(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return "一键满级";
                case TrainerLanguage.TraditionalChinese: return "一鍵滿級";
                case TrainerLanguage.Japanese: return "一括最大Lv";
                case TrainerLanguage.Korean: return "일괄 마스터";
                default: return "MAX ALL";
            }
        }

        public static string GetUnlockStagesBtn(TrainerLanguage lang)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return "一键全解锁";
                case TrainerLanguage.TraditionalChinese: return "一鍵全解鎖";
                case TrainerLanguage.Japanese: return "全ステージ解放";
                case TrainerLanguage.Korean: return "전체 해금";
                default: return "UNLOCK ALL";
            }
        }

        public static string GetDamageLabel(TrainerLanguage lang, int idx)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese:
                    switch (idx) { case 1: return "2x 伤害"; case 2: return "5x 伤害"; case 3: return "10x 伤害"; case 4: return "一击必杀"; default: return "1x (原版)"; }
                case TrainerLanguage.TraditionalChinese:
                    switch (idx) { case 1: return "2x 傷害"; case 2: return "5x 傷害"; case 3: return "10x 傷害"; case 4: return "一擊必殺"; default: return "1x (原版)"; }
                case TrainerLanguage.Japanese:
                    switch (idx) { case 1: return "2x ダメージ"; case 2: return "5x ダメージ"; case 3: return "10x ダメージ"; case 4: return "一撃必殺"; default: return "1x (標準)"; }
                case TrainerLanguage.Korean:
                    switch (idx) { case 1: return "2x 데미지"; case 2: return "5x 데미지"; case 3: return "10x 데미지"; case 4: return "일격필살"; default: return "1x (기본)"; }
                default:
                    switch (idx) { case 1: return "2x DMG"; case 2: return "5x DMG"; case 3: return "10x DMG"; case 4: return "ONE-HIT KILL"; default: return "1x (Default)"; }
            }
        }

        public static string GetSpeedLabel(TrainerLanguage lang, int idx)
        {
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese:
                    switch (idx) { case 0: return "0.5x 子弹时间"; case 1: return "0.75x 慢放"; case 3: return "1.5x 加速"; case 4: return "2.0x 极速"; default: return "1.0x 原速"; }
                case TrainerLanguage.TraditionalChinese:
                    switch (idx) { case 0: return "0.5x 子彈時間"; case 1: return "0.75x 慢放"; case 3: return "1.5x 加速"; case 4: return "2.0x 極速"; default: return "1.0x 原速"; }
                case TrainerLanguage.Japanese:
                    switch (idx) { case 0: return "0.5x スロー"; case 1: return "0.75x 低速"; case 3: return "1.5x 倍速"; case 4: return "2.0x 高速"; default: return "1.0x 標準"; }
                case TrainerLanguage.Korean:
                    switch (idx) { case 0: return "0.5x 슬로우"; case 1: return "0.75x 감속"; case 3: return "1.5x 가속"; case 4: return "2.0x 초고속"; default: return "1.0x 기본"; }
                default:
                    switch (idx) { case 0: return "0.5x Slow-Mo"; case 1: return "0.75x Slow"; case 3: return "1.5x Fast"; case 4: return "2.0x Turbo"; default: return "1.0x Normal"; }
            }
        }

        public static string[] GetRowTitles(TrainerLanguage lang, int coins)
        {
            string cStr;
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese:
                    cStr = coins >= 0 ? ("当前 " + coins) : "存档内生效";
                    return new[]
                    {
                        "无敌模式 / 免疫硬直",
                        "技能零冷却 (1 / 2 / 3 技能)",
                        "无限必杀槽 (SP 满能量)",
                        "攻击伤害倍率",
                        "全局游戏变速",
                        "全武器自由切换 (斧/锤/枪)",
                        "增加金币 (" + cStr + ")",
                        "全齿轮 (CodeGear) 一键满级",
                        "解锁全部 32 关与全武器"
                    };

                case TrainerLanguage.TraditionalChinese:
                    cStr = coins >= 0 ? ("當前 " + coins) : "存檔內生效";
                    return new[]
                    {
                        "無敵模式 / 免疫硬直",
                        "技能零冷卻 (1 / 2 / 3 技能)",
                        "無限必殺槽 (SP 滿能量)",
                        "攻擊傷害倍率",
                        "全局遊戲變速",
                        "全武器自由切換 (斧/錘/槍)",
                        "增加金幣 (" + cStr + ")",
                        "全齒輪 (CodeGear) 一鍵滿級",
                        "解鎖全部 32 關與全武器"
                    };

                case TrainerLanguage.Japanese:
                    cStr = coins >= 0 ? ("所持 " + coins) : "セーブ読込後";
                    return new[]
                    {
                        "無敵モード / のけぞり無効",
                        "スキルクールタイム 0",
                        "SP ゲージ常時 MAX",
                        "与ダメージ倍率",
                        "ゲームスピード変更",
                        "全武器切替解放 (斧/槌/銃)",
                        "コイン追加 (" + cStr + ")",
                        "全ギア (CodeGear) 最大Lv",
                        "全 32 ステージ＆全武器解放"
                    };

                case TrainerLanguage.Korean:
                    cStr = coins >= 0 ? ("보유 " + coins) : "세이브 로드 후";
                    return new[]
                    {
                        "무적 모드 / 경직 무시",
                        "스킬 쿨타임 0 (스킬 1/2/3)",
                        "SP 필살기 게이지 무한",
                        "공격 데미지 배율",
                        "게임 속도 조절",
                        "모든 무기 전환 해금 (도끼/해머/총)",
                        "코인 추가 (" + cStr + ")",
                        "모든 기어 (CodeGear) 최대 레벨",
                        "전체 32 스테이지 해금"
                    };

                default:
                    cStr = coins >= 0 ? ("Now: " + coins) : "In-Save Only";
                    return new[]
                    {
                        "God Mode & No Hit-Stun",
                        "Zero Skill Cooldown (1 / 2 / 3)",
                        "Infinite SP Special Gauge",
                        "Attack Damage Multiplier",
                        "Global Game Speed",
                        "Unlock All Weapons (Axe/Hammer/Gun)",
                        "Add Tera Coins (" + cStr + ")",
                        "Max All CodeGear Upgrades",
                        "Unlock All 32 Stages & Weapons"
                    };
            }
        }

        public static string FormatToastToggle(TrainerLanguage lang, int rowIndex, bool state)
        {
            string[] names = GetRowTitles(lang, -1);
            string title = (rowIndex >= 0 && rowIndex < names.Length) ? names[rowIndex] : "";
            string status = GetTogglePillText(lang, state);
            return title + " : " + status;
        }

        public static string FormatToastCoins(TrainerLanguage lang, bool isMax, int total, bool ok)
        {
            if (!ok)
            {
                switch (lang)
                {
                    case TrainerLanguage.SimplifiedChinese: return "请先加载存档后再执行此操作";
                    case TrainerLanguage.TraditionalChinese: return "請先載入存檔後再執行此操作";
                    case TrainerLanguage.Japanese: return "先にセーブデータをロードしてください";
                    case TrainerLanguage.Korean: return "먼저 세이브 데이터를 불러와 주세요";
                    default: return "Load a save slot first!";
                }
            }
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return isMax ? ("金币已满：" + total) : ("金币 +10,000 (当前 " + total + ")");
                case TrainerLanguage.TraditionalChinese: return isMax ? ("金幣已滿：" + total) : ("金幣 +10,000 (當前 " + total + ")");
                case TrainerLanguage.Japanese: return isMax ? ("コイン最大：" + total) : ("コイン +10,000 (所持 " + total + ")");
                case TrainerLanguage.Korean: return isMax ? ("코인 최대치: " + total) : ("코인 +10,000 (보유 " + total + ")");
                default: return isMax ? ("Max Coins Set: " + total) : ("+10,000 Coins (Total: " + total + ")");
            }
        }

        public static string FormatToastActionDone(TrainerLanguage lang, bool isGears, bool ok)
        {
            if (!ok) return FormatToastCoins(lang, false, 0, false);
            switch (lang)
            {
                case TrainerLanguage.SimplifiedChinese: return isGears ? "全齿轮 (CodeGear) 已升至满级！" : "已解锁全部 32 关与全部武器！";
                case TrainerLanguage.TraditionalChinese: return isGears ? "全齒輪 (CodeGear) 已升至滿級！" : "已解鎖全部 32 關與全部武器！";
                case TrainerLanguage.Japanese: return isGears ? "全ギアを最大レベルに強化しました！" : "全 32 ステージと全武器を解放しました！";
                case TrainerLanguage.Korean: return isGears ? "모든 기어가 최대 레벨로 강화되었습니다!" : "전체 32 스테이지와 무기가 해금되었습니다!";
                default: return isGears ? "All CodeGears upgraded to MAX level!" : "Unlocked all 32 stages & all weapons!";
            }
        }
    }
}
