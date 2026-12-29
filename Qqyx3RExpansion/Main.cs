using HarmonyLib;
using System.Linq;
using System.Reflection;
using UnityModManagerNet;
using UnityEngine;
using Kingmaker.Blueprints.JsonSystem;
using BlueprintCore.Utils;
using Kingmaker.Blueprints.Classes;

namespace Qqyx3RExpansion;

public static class Main {
    internal static Harmony HarmonyInstance;
    internal static UnityModManager.ModEntry.ModLogger Log;
    /// <summary>mod 安装目录（由 UMM 提供）。自定义资源（如 <c>Icons\*.png</c>）放这里。</summary>
    internal static string ModPath;
    /// <summary>UMM 设置（设置页面里的选项）。</summary>
    internal static Settings ModSettings;
    // Freeze the ruleset for the whole process. This avoids changing shared blueprints
    // or granting new resources while an existing campaign is loaded.
    internal static bool ExpandedPsionicsEnabled { get; private set; } = true;
    /// <summary>TabletopTweaks-Core 的 mod 上下文（本 mod 的前置，新超魔等机制要用它的 API）。</summary>
    internal static QqyxModContext Context;

    public static bool Load(UnityModManager.ModEntry modEntry) {
        Log = modEntry.Logger;
        ModPath = modEntry.Path;
        var harmonyAssembly=typeof(Harmony).Assembly;
        var harmonyVersion=harmonyAssembly.GetName().Version;
        Log.Log("[3R] Bound Harmony "+harmonyVersion+" at "+harmonyAssembly.Location);
        if(StartupChecks.UnsupportedHarmony(harmonyVersion)) {
            Log.Error("[3R] Harmony 2.0.4 or older cannot inject __runOriginal. Update Unity Mod Manager/Harmony (2.3.6 verified), and remove conflicting old versions; no 3R patches installed.");
            return false;
        }
        var missing=StartupChecks.MissingAssets(ModPath);
        if(missing.Count>0) {
            Log.Error("[3R] Incomplete installation. Reinstall the complete ZIP before enabling this mod. Missing or empty assets: "+string.Join(", ",missing));
            return false;
        }
        ModSettings = UnityModManager.ModSettings.Load<Settings>(modEntry);
        ExpandedPsionicsEnabled = ModSettings.EnableExpandedPsionics;
        Context = new QqyxModContext(modEntry);
        modEntry.OnGUI = OnGUI;
        modEntry.OnSaveGUI = OnSaveGUI;
        HarmonyInstance = new Harmony(modEntry.Info.Id);
        try {
            HarmonyInstance.PatchAll(Assembly.GetExecutingAssembly());
        } catch(Exception ex) {
            try { HarmonyInstance.UnpatchAll(HarmonyInstance.Id); }
            catch(Exception cleanup) { Log.Error("[3R] Could not fully remove startup patches: "+cleanup); }
            Log.Error("[3R] Patch installation failed with Harmony "+harmonyVersion+
                " ("+harmonyAssembly.Location+"). Harmony 2.3.6 was verified; check mixed/old versions. "+ex);
            return false;
        }
        return true;
    }

    public static void OnGUI(UnityModManager.ModEntry modEntry) {
        GUILayout.BeginVertical();

        GUILayout.Label("卷宗学者（Archivist）—— 卷宗表的内容");
        ModSettings.AllowDomainSpells = GUILayout.Toggle(
            ModSettings.AllowDomainSpells,
            " 允许抄录领域法术（把全部 37 张领域法术表并入卷宗表）");
        ModSettings.AllowMythicDivineSpells = GUILayout.Toggle(
            ModSettings.AllowMythicDivineSpells,
            " 允许抄录神话法术（把神术系道途法术并入卷宗表：天使 / 御衡者 / 阿兹拉塔 / 恶魔）");

        GUILayout.Space(8);
        GUILayout.Label("缺陷（Drawbacks）—— 可选房规");
        ModSettings.EnableDrawbacks = GUILayout.Toggle(
            ModSettings.EnableDrawbacks,
            " 启用缺陷（创建角色时可以选择，每个缺陷换取一个奖励专长）");

        GUILayout.Space(4);
        GUILayout.Label("　改动会在下次启动游戏时生效。");

        GUILayout.Space(8);
        GUILayout.Label("灵能 —— 可选扩展房规");
        ModSettings.EnableExpandedPsionics = GUILayout.Toggle(
            ModSettings.EnableExpandedPsionics, " 扩展灵能（房规强力资源警告）");
        GUILayout.Label("　启用灵使合书专属神话异能及强化后的十环异能。改动在重启游戏后生效。");
        if (ModSettings.EnableExpandedPsionics != ExpandedPsionicsEnabled)
            GUILayout.Label("　设置已更改：重启前仍按当前规则运行。");
        IndependentUiPreferences.DrawSettings(ModSettings);

        Psionics.PsionicsEngine.DrawDiagnostics();
#if QQYX_TRAINING_DUMMY
        TrainingDummy.DrawGUI();
#endif
        GUILayout.EndVertical();
    }

    /// <summary>UMM 在保存设置时调用。</summary>
    private static void OnSaveGUI(UnityModManager.ModEntry modEntry) {
        ModSettings.Save(modEntry);
    }

    [HarmonyPatch(typeof(BlueprintsCache))]
    public static class BlueprintsCaches_Patch {
        private static bool Initialized = false;
        private static bool PsionBaseReady;
        private static readonly System.Collections.Generic.List<string> FailedModules=new();

        // 用 Priority.Last 而不是 First：
        // 「卷宗表」是把各神术法术表合并出来的，必须等**其他 mod** 先把它们的法术
        // 登记进牧师/德鲁伊等表之后再合并，否则会漏掉别人新增的法术。
        // （UnityModManager 的 patch 顺序就是 Harmony priority：数值高的先跑。）
        [HarmonyPriority(Priority.Last)]
        [HarmonyPatch(nameof(BlueprintsCache.Init)), HarmonyPostfix]
        public static void Init_Postfix() {
            try {
                if (Initialized) {
                    Log.Log("Already initialized blueprints cache.");
                    return;
                }
                Initialized = true;

                Log.Log("Patching blueprints.");

                // 每个内容单独 try-catch：某个内容注册失败时，后面的内容仍然会正常注册。
                // （曾经因为鬼击术的图标写法有误抛异常，导致它之后的内容全部没注册。）
                ConfigureSafely("猛扑野蛮人", PounceBarbarian.Configure);
                ConfigureSafely("旋风狂暴", WhirlingFrenzy.Configure);
                ConfigureSafely("3r神能", DivinePower3R.Configure);
                ConfigureSafely("赞颂", Recitation.Configure);
                ConfigureSafely("高等/进阶提升抗力", ResistanceSpells.Configure);
                ConfigureSafely("鬼击术", Wraithstrike.Configure);
                ConfigureSafely("黑暗之炎", Darkfire.Configure);
                ConfigureSafely("辉耀护甲", LuminousArmor.Configure);
                ConfigureSafely("法术持久（3.5）", PersistentSpell.Configure);
                ConfigureSafely("额外驱散（3r）", ExtraTurning3R.Configure);
                ConfigureSafely("神圣超魔", SacredMetamagic.Configure);
                ConfigureSafely("神圣驱魔师", SacredExorcist.Configure);
                ConfigureSafely("小物品（遗骨圣徽 / 夜枝）", QqyxItems.Configure);
                ConfigureSafely("Empowered spellshards", EmpoweredSpellshards.Configure);
                ConfigureSafely("新物品（大贤者法衣 / 流浪者草鞋 / 流浪者长袍）", NewItems.Configure);
                ConfigureSafely("传说地点（沃尔吉夫商店）", LegendaryPlacesShop.Configure);
                ConfigureSafely("蛙神寺（传说地点商品）", FrogGodFane.Configure);
                ConfigureSafely("超魔风暴（传说地点商品）", MetamagicStorm.Configure);
                ConfigureSafely("云座（传说地点商品）", CloudSeat.Configure);
                ConfigureSafely("忏悔匣（传说地点商品）", Shriver.Configure);
                ConfigureSafely("冰封凝视", FreezingGlance.Configure);
                ConfigureSafely("心脏冻毙", Heartfreeze.Configure);
                ConfigureSafely("拣选命运", ChooseDestiny.Configure);
                ConfigureSafely("巨兽术", GiantSize.Configure);
                ConfigureSafely("光之矛", LucentLance.Configure);
                ConfigureSafely("震慑射线", StunRay.Configure);
                ConfigureSafely("真名", TrueName.Configure);
                // 反魔场暂不实现：区域压制依赖游戏自带 AntimagicFieldEffectBuff（免疫所有法术，过强），
                // 且召唤物/虚体判定在实测中表现不稳定，先屏蔽。
                // ConfigureSafely("反魔场", AntimagicField.Configure);
                ConfigureSafely("衰败汲取", FellDrain.Configure);
                // 冰魅杀手暂时屏蔽：生成敌人蓝图 + 宠物槽的组合行为不可控，等以后重做
                // ConfigureSafely("冰魅杀手", IceAssassin.Configure);
                ConfigureSafely("秘火戒指", MysticFireRing.Configure);
                ConfigureSafely("移位脚镯", AnkletOfTranslocation.Configure);
                ConfigureSafely("神术施法材料", DivineSpellMaterials.Configure);
                ConfigureSafely("Augment crystals", Qqyx3RExpansion.Crystals.AugmentCrystalContent.Configure);
                ConfigureSafely("伙伴项圈", BeastfriendCollar.Configure);
                ConfigureSafely("猛禽面具", RaptorsMask.Configure);
                ConfigureSafely("预知戒指", RingOfAnticipation.Configure);
                ConfigureSafely("新专长（影之刃 / 森林射手 / 突击尖兵）", QqyxFeats.Configure);
                ConfigureSafely("塞壬的恩典", SirinesGrace.Configure);
                ConfigureSafely("龙之力量", DraconicMight.Configure);
                ConfigureSafely("信念", Conviction.Configure);
                ConfigureSafely("箭矢散裂", Arrowsplit.Configure);
                ConfigureSafely("猎者之眼与鹰眼", Archery3R.Configure);
                ConfigureSafely("群体信念", ConvictionMass.Configure);
                ConfigureSafely("瑞雪之歌", Snowsong.Configure);
                ConfigureSafely("腐囊强化", NecroticEmpowerment.Configure);
                ConfigureSafely("荒野行者（进阶职业）", Wildrunner.Configure);

                // ⚠ 卷宗学者必须放在**最后**：它注册时会把 8 张神术表合并成一张「卷宗表」
                //    （SpellListConfigurator.New 的一次性快照）。若排在前面，
                //    之后注册的法术就进不了卷宗学者的法术书。
#if QQYX_3R_112
                ConfigureSafely("Anyspell in the Magic domain", Anyspell.Configure);
#endif
                ConfigureSafely("卷宗学者", Archivist.Configure);

                // 武士 是新的基础职业：先建拔刀术专长与拔刀术，再建职业本体。
                ConfigureSafely("拔刀术专长（快速拔刀术 / 拔刀专精，含神话版）", IaijutsuFeats.Configure);
                ConfigureSafely("拔刀术", Iaijutsu.Configure);
                ConfigureSafely("武士（新基础职业）", OaSamurai.Configure);
                ConfigureSafely("Nine Swords - Warblade", NineSwords.Warblade.Configure);
                ConfigureSafely("Nine Swords - Extra Careers", NineSwords.MartialClasses.Configure);
                ConfigureSafely("Nine Swords - Mythic Initiator", NineSwords.MartialMythicInitiator.Configure);
                ConfigureSafely("Nine Swords - Mythic Dual Stance", NineSwords.MartialMythicDualStance.Configure);
                ConfigureSafely("UC盗法者", Spellthief.SpellthiefRuntime.Configure);
                ConfigureSafely("增强晶体", ThreeR.Crystals.CrystalPanel.Attach);
                ConfigureSafely("Nine Swords - White Raven", () => { NineSwords.WhiteRaven.Configure(); NineSwords.WhiteRavenPanel.Attach(); });
                ConfigureSafely("Nine Swords - Gear", NineSwords.MartialGear.Configure);
                ConfigureSafely("Nine Swords - Battle Feats", NineSwords.MartialBattleFeats.Configure);
                ConfigureSafely("Nine Swords - Recovery Feats", NineSwords.MartialRecoveryFeats.Configure);
                ConfigureSafely("Nine Swords - Training Feats", NineSwords.MartialTrainingFeats.Configure);
                ConfigureSafely("Nine Swords - Style Feats", NineSwords.MartialStyleFeats.Configure);
                ConfigureSafely("Nine Swords - Stone Power", NineSwords.MartialStonePower.Configure);
                ConfigureSafely("Nine Swords - Setting Sun Attack", NineSwords.SettingSunStunning.Configure);
                ConfigureSafely("Nine Swords - Unarmed Feats", NineSwords.MartialUnarmedFeats.Configure);
                // 拔刀师是进阶职业，前提要用到拔刀术与快速拔刀术
                ConfigureSafely("拔刀师（进阶职业）", IaijutsuMaster.Configure);
                // 魂之弓是进阶职业：先建「投掷灵刃」专长，再建职业本体
                ConfigureSafely("魂之弓（进阶职业）", Soulbow.Configure);
                PsionBaseReady = ConfigureSafely("灵能核心引擎", Psionics.PsionicsEngine.Configure);
                if(PsionBaseReady) PsionBaseReady = ConfigureSafely("心灵术士异能", Psionics.PsionPowers.Configure) && Psionics.PsionPowers.Ready;
                else FailedModules.Add("心灵术士异能 (missing engine prerequisite)");
#if QQYX_TRAINING_DUMMY
                ConfigureSafely("测试假人", TrainingDummy.Configure);
#endif
                ConfigurePsion("M3 首批异能", Psionics.PsionM3.Configure);
                ConfigurePsion("M3 一级减速与士气", Psionics.PsionM3General.Configure);
                ConfigurePsion("M3 一级预知与皮肤增厚", Psionics.PsionL1Buffs.Configure);
                ConfigurePsion("M3 一级操控物体", Psionics.PsionL1Control.Configure);
                ConfigurePsion("M3 一级星质构装体", Psionics.PsionL1Astral.Configure);
                ConfigurePsion("M3 一级灵能魅惑", Psionics.PsionL1Charm.Configure);
                ConfigurePsion("PsionL2Buffs", Psionics.PsionL2Buffs.Configure);
                ConfigurePsion("PsionL2Attack", Psionics.PsionL2Attack.Configure);
                ConfigurePsion("PsionL2Mental", Psionics.PsionL2Mental.Configure);
                ConfigurePsion("PsionL2Multi", Psionics.PsionL2Multi.Configure);
                ConfigurePsion("PsionL2Utility", Psionics.PsionL2Utility.Configure);
                ConfigurePsion("PsionL2BrainLock", Psionics.PsionL2BrainLock.Configure);
                ConfigurePsion("PsionL4Utility", Psionics.PsionL4Utility.Configure);
                ConfigurePsion("PsionL4Attack", Psionics.PsionL4Attack.Configure);
                ConfigurePsion("PsionL4Buffs", Psionics.PsionL4Buffs.Configure);
                ConfigurePsion("PsionL4Control", Psionics.PsionL4Control.Configure);
                ConfigurePsion("PsionL4Mindwipe", Psionics.PsionL4Mindwipe.Configure);
                ConfigurePsion("PsionL4DeathUrge", Psionics.PsionL4DeathUrge.Configure);
                ConfigurePsion("PsionL4EmpathicFeedback", Psionics.PsionL4EmpathicFeedback.Configure);
                ConfigurePsion("PsionL3HeavyEarth", Psionics.PsionL3HeavyEarth.Configure);
                ConfigurePsion("PsionL4Backfill", Psionics.PsionL4Backfill.Configure);
#if QQYX_3R_112
                ConfigureSafely("反应法术", Reactions.ReactionSpells.Configure);
                ConfigureSafely("高等镜影术", Reactions.ReactionGreaterMirrorImage.Configure);
                ConfigureSafely("阴影斗篷", Reactions.ReactionShadowCloak.Configure);
                ConfigureSafely("Counterspell and Battlemagic Perception", Counterspells.CounterspellContent.Configure);
                ConfigureSafely("Illumian", Illumian.IllumianRace.Configure);
                ConfigureSafely("Runestaff of Power", RunestaffOfPower.Configure);
                ConfigureSafely("Ring of Spell-Battle", Reactions.ReactionSpellBattleRing.Configure);
                ConfigureSafely("Belt of Battle", BeltOfBattle.Configure);
                ConfigureSafely("3R Bardic feats", Bardic3R.ThreeRBardic.Configure);
                ConfigureSafely("Vest of Legends", Bardic3R.BardVest.Configure);
                ConfigureSafely("Courage enhancements", () => { Bardic3R.BardicCourageExtras.Configure(); Log?.Log("[Bardic3R] Registered: Courage enhancements"); });
                ConfigureSafely("Nine Swords - Song of the White Raven", NineSwords.WhiteRavenSong.Configure);
                ConfigureSafely("Snowflake Wardance", () => { Bardic3R.BardicWardance.Configure(); Log?.Log("[Bardic3R] Registered: Snowflake Wardance"); });
                ConfigureSafely("Creaking Cacophony", () => { Bardic3R.BardicCacophony.Configure(); Log?.Log("[Bardic3R] Registered: Creaking Cacophony"); });
                ConfigureSafely("3R Polymorph", Polymorph3R.ThreeRPolymorphSpells.Configure);
                ConfigureSafely("3R Transfer Forms", Polymorph3R.ThreeRShapeRuntime.ConfigureTransfer);
#endif
                ConfigurePsion("M3 一级目录校验", Psionics.PsionLearning.VerifyFirstRankRegistration);
                ConfigurePsion("PsionL3Attack", Psionics.PsionL3Attack.Configure);
                ConfigurePsion("PsionL3Buffs", Psionics.PsionL3Buffs.Configure);
                ConfigurePsion("PsionL3Control", Psionics.PsionL3Control.Configure);
                ConfigurePsion("PsionL3EnergyFields", Psionics.PsionL3EnergyFields.Configure);
                ConfigurePsion("PsionL3Transfer", Psionics.PsionL3Transfer.Configure);
                ConfigurePsion("PsionL3Hustle", Psionics.PsionL3Hustle.Configure);
                ConfigurePsion("PsionL3TimeHop", Psionics.PsionL3TimeHop.Configure);
                ConfigurePsion("M3 二环目录校验", Psionics.PsionLearning.VerifySecondRankRegistration);
                ConfigurePsion("M3 三环目录校验", Psionics.PsionLearning.VerifyThirdRankRegistration);
                ConfigurePsion("PsionL5", Psionics.PsionL5.Configure);
                ConfigurePsion("PsionL5Body", Psionics.PsionL5Body.Configure);
                ConfigurePsion("PsionL5Break", Psionics.PsionL5Break.Configure);
                ConfigurePsion("PsionL5Delayed", Psionics.PsionL5Delayed.Configure);
                ConfigurePsion("PsionL5Feedback", Psionics.PsionL5Feedback.Configure);
                ConfigurePsion("PsionL5Current", Psionics.PsionL5Current.Configure);
                ConfigurePsion("PsionL5Shambler", Psionics.PsionL5Shambler.Configure);
                ConfigurePsion("PsionL5Buffer", Psionics.PsionL5Buffer.Configure);
                ConfigurePsion("PsionL5Catalog", Psionics.PsionL5.VerifyRegistration);
#if QQYX_TRAINING_DUMMY
                if (Psionics.PsionicsEngine.DiagnosticsEnabled)
                    ConfigurePsion("PsionL5StandardProbe", Psionics.PsionL5StandardProbe.Configure);
#endif
                ConfigurePsion("PsionLHigh", Psionics.PsionLHigh.Configure);
#if QQYX_3R_112
                ConfigureSafely("Arcane Time Stop", ArcaneTimeStop.Configure);
#endif
                ConfigurePsion("PsionKalashtarRace", Psionics.PsionKalashtarRace.Configure);
                ConfigurePsion("PsionPowerLink", Psionics.PsionPowerLink.Configure);
                ConfigurePsion("PsionSkins", Psionics.PsionSkins.Configure);
                ConfigurePsion("PsionM4Feats", Psionics.PsionM4Feats.Configure);
                ConfigurePsion("PsionMythicFeats", Psionics.PsionMythicFeats.Configure);
                ConfigurePsion("PsionL4Catalog", Psionics.PsionLearning.VerifyFourthRankRegistration);
                PsionBaseReady = ConfigurePsion("心灵术士", Psionics.PsionClass.Configure) && Psionics.PsionClass.Ready;
                ConfigurePsion("灵奥法师", Cerebremancer.Configure);
                ConfigurePsion("灵能秘术", Psionics.Psiotheurgist.Configure);
                ConfigurePsion("PsionAzataMerge", Psionics.PsionAzataMerge.Configure);
                ConfigurePsion("PsionAzataMythicBook", Psionics.PsionAzataMythicBook.Configure);
                ConfigurePsion("PsionMythicAbilities", Psionics.PsionMythicAbilities.Configure);
#if QQYX_3R_112
                ConfigurePsion("Bubble Buffs psionic compatibility", Psionics.PsionicAutoBuffBubble.Configure);
#endif

                // ⚠ 缺陷必须放在**所有专长注册之后**：它会把
                //   BasicFeatSelection.AllFeatures 快照复制成「缺陷补偿专长」池，
                //   排前面的话本 mod 后注册的专长（影之刃、拔刀术专长、投掷灵刃…）
                //   都不在补偿池里。它改的是全局共享的 1 级专长进度表，默认关闭。
                if (ModSettings.EnableDrawbacks) {
                    ConfigureSafely("缺陷（可选房规）", Drawbacks.Configure);
                }

                // 延迟配置队列里既有缺陷系统（改共享的 1 级进度表），
                // 也有拔刀师注册「快速拔刀术」专长（改共享的普通专长表）。
                // 两者都必须在所有蓝图加载完成后统一应用一次，所以这里无条件调用；
                // 队列为空时它是空操作（幂等）。
                ApplyDelayedBlueprints();
                // 等全部法术入表，再扫描哪些法术可以选衰败汲取。
                ConfigureSafely("衰败汲取法术适用性", FellDrain.OpenOnDamageSpells);
#if QQYX_3R_112
                ConfigureSafely("3R Scroll merchants", ThreeRScrollVendor.Configure);
#endif

            } catch (Exception e) {
                Log.Error(string.Concat("Failed to initialize.", e));
            } finally {
                if(FailedModules.Count>0) Log.Error("[3R] Initialization incomplete; failed/skipped modules: "+string.Join(", ",FailedModules)+". Do not retry on partially registered blueprints; restart after fixing installation.");
            }
        }

        private static bool ConfigurePsion(string name, Action configure) {
            if(PsionBaseReady) return ConfigureSafely(name,configure);
            FailedModules.Add(name+" (missing psion prerequisite)");
            return false;
        }

        /// <summary>单独注册一个内容，且记录失败。不得重复注册已有的部分蓝图。</summary>
        private static bool ConfigureSafely(string name, Action configure) {
            try {
                configure(); return true;
            } catch (Exception e) {
                FailedModules.Add(name);
                Log.Error(string.Concat("注册「", name, "」失败：", e.ToString()));
                return false;
            }
        }
    }

    /// <summary>应用延迟配置（幂等：队列空时什么都不做）。</summary>
    internal static void ApplyDelayedBlueprints() {
        try {
            BlueprintCore.Blueprints.CustomConfigurators.RootConfigurator<
                Kingmaker.Blueprints.Root.BlueprintRoot,
                BlueprintCore.Blueprints.Configurators.Root.RootConfigurator>.ConfigureDelayedBlueprints();
            Log?.Log("[蓝图] ConfigureDelayedBlueprints 已调用");
        } catch (System.Exception e) {
            Log?.Log(string.Concat("应用延迟配置失败：", e.ToString()));
            return;
        }

        // 缺陷的补偿专长池是 BasicFeatSelection 的快照。这里在延迟配置全部应用完
        // （以及其他 mod 可能也加过专长）之后再同步一次，这样本 mod 和其他 mod
        // 的专长都能出现在缺陷补偿池里。
        try { FeatPools.Audit(); }
        catch (Exception e) { Log?.Log("[FeatPools] Audit failed: " + e); }
        Drawbacks.SyncBonusFeats();


        // 诊断：确认缺陷的两个选择表真的写进了 1 级共享进度表。
        try {
            var prog = BlueprintTool.Get<BlueprintProgression>("5b72dd2ca2cb73b49903806ee8986325");
            var lvl1 = prog.LevelEntries == null ? null : prog.LevelEntries.FirstOrDefault(e => e.Level == 1);
            if (lvl1 == null) {
                Log?.Log("[诊断] BasicFeatsProgression 找不到 Level=1 条目");
                return;
            }
            var guids = lvl1.Features
                .Where(f => f != null)
                .Select(f => f.AssetGuid.ToString())
                .ToList();
            bool has1 = guids.Contains("c3f5daea7fd9415a9bf73af76960c2f8");
            bool has2 = guids.Contains("5d29f1422bbf41f8a81b8de1bc300807");
            Log?.Log("[诊断] 1 级条目共 " + guids.Count + " 个 Feature；缺陷槽 1=" + has1 + " 槽 2=" + has2);
        } catch (System.Exception e) {
            Log?.Log(string.Concat("[诊断] 读取 BasicFeatsProgression 失败：", e.Message));
        }
    }

    /// <summary>
    /// 应用 BlueprintCore 的**延迟配置**。
    ///
    /// <para>
    /// 为什么需要这个：缺陷系统要改「所有角色共享的 1 级进度表」
    /// （<c>Classes/Basic/BasicFeatsProgression</c>）以及 <c>BlueprintRoot</c> 里对它的引用。
    /// 这两处如果在 <c>BlueprintsCache.Init</c> 期间直接改，会被后续的蓝图加载覆盖掉，
    /// 表现为「在游戏里完全没生效」。
    /// </para>
    ///
    /// <para>
    /// 正确做法（照抄 Path of War 的武术实现）：用 <c>Configure(false)</c> 把修改排进
    /// BlueprintCore 的延迟队列，等 <c>StartGameLoader.LoadPackTOC</c> 把蓝图包全部加载完之后，
    /// 再统一应用。
    /// </para>
    /// </summary>
    [HarmonyPatch(typeof(StartGameLoader))]
    public static class StartGameLoader_Patch {
        [HarmonyPostfix]
        [HarmonyPatch("LoadPackTOC")]
        public static void LoadPackTOC_Postfix() {
            // 延迟配置队列里既有缺陷系统（改共享的 1 级进度表），
            // 也有拔刀师注册「快速拔刀术」专长（改共享的普通专长表）。
            // 所以这里不能再按缺陷开关直接 return —— 关闭缺陷时那批修改仍然要应用。
            try {
                ApplyDelayedBlueprints();
                Log?.Log("[蓝图] 已应用延迟配置");
            } catch (Exception e) {
                Log?.Log(string.Concat("应用延迟配置失败：", e.ToString()));
            }
        }
    }
}
