using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DiplomacyOverhaul
{
    // 两条政治轴：保守(-1) → 激进(+1)，分权(-1) → 集权(+1)
    public enum PolicyAxis
    {
        Radical,
        Central
    }

    public enum PolicyTab
    {
        Domestic,
        Military,
        Diplomacy
    }

    // 一项国家政策：几个选项依次排在一条轴上。现行选项存在 kingdom.data 里，
    // 国家政体例外，直接读写政体大类
    public class Policy : Issue
    {
        public string id;
        public PolicyTab tab;
        public string icon;
        // 通过要多少议席赞成
        public float threshold = 0.5f;
        // 还没有效果的政策：界面里摆出来但不能点，不提案，不算进国家坐标
        public bool active = true;
        public Func<Kingdom, bool> shown = _ => true;
        public Func<Kingdom, bool> proposable;
        public Func<Kingdom, int> read;
        public Action<Kingdom, int> write;
        // 收归中央的兵和钱：现行一档比势力想要的更集中时，它的不满算削藩
        public bool crown;

        // 议会关掉时政策不起作用：都按中间一档算，这一档的效果和原版一样（国家政体例外，就是政体本身）
        public int Get(Kingdom pKingdom)
        {
            if (read != null) return read(pKingdom);
            if (!Settings.ParliamentEnabled) return Policies.Default;
            pKingdom.data.get(id, out int value, -1);
            return value < 0 || value >= count ? Policies.Default : value;
        }

        public void Set(Kingdom pKingdom, int pOption)
        {
            // 改税收体制记进国库的账簿
            if (id == Policies.Tax && Get(pKingdom) != pOption) Ledger.Log(pKingdom, "vd_ledger_tax", OptionKey(pOption));
            if (write != null) write(pKingdom, pOption);
            else pKingdom.data.set(id, pOption);
            // 海军方针改了陆上单位的伤害，让全国单位重算属性
            if (id == Policies.Navy)
                foreach (Actor a in pKingdom.units) a.setStatsDirty();
        }

        public bool CanPropose(Kingdom pKingdom) => active && shown(pKingdom) && (proposable == null || proposable(pKingdom));

        // General issues keep their existing ranges and preference centers.
        internal bool PermitsOption(Kingdom kingdom, int option) =>
            option >= 0 && option < count &&
            (id != Policies.CivicWageSchedule || option != 2 || Policies.CanShareWage(kingdom)) &&
            (id != Policies.CivicPayroll ||
                (option != Policies.KingPersonalCashCivicPayroll || Policies.CanKingPersonalCash(kingdom)) &&
                (option != Policies.RoyalTreasuryCivicPayroll || Policies.CanRoyalTreasuryPayroll(kingdom)) &&
                (option != Policies.MunicipalGoldCivicPayroll || Policies.CanMunicipalPayroll(kingdom)));

        public override float Center(int option)
        {
            if (id != Policies.CivicPayroll) return base.Center(option);
            // Preserve the exact historical positions of Off and Local Leader when adding option 2.
            if (option == Policies.NoCivicPayroll) return -0.5f;
            if (option == Policies.LocalLeaderCivicPayroll) return 0.5f;
            if (option == Policies.RoyalTreasuryCivicPayroll) return 0.25f;
            if (option == Policies.MunicipalGoldCivicPayroll) return 0.375f;
            return option == Policies.KingPersonalCashCivicPayroll ? 1f : base.Center(option);
        }

        public string OptionKey(int pOption) => id + "_" + pOption;

        // 共和国没有王室，有的选项换一个名字
        public string OptionName(Kingdom pKingdom, int pOption)
        {
            string key = OptionKey(pOption);
            if (Government.IsRepublic(pKingdom) && LocalizedTextManager.stringExists(key + "_republic")) key += "_republic";
            return key;
        }
    }

    public static class Policies
    {
        public const int Default = 1;

        public const string Tax = "vd_pol_tax";
        public const string Territory = "vd_pol_territory";
        public const string Form = "vd_pol_form";
        public const string Office = "vd_pol_office";
        public const string Customs = "vd_pol_customs";
        public const string Construction = "vd_pol_construction";
        public const string CivicPayroll = "vd_pol_civic_payroll";
        public const string CivicRealmLending = "vd_pol_civic_realm_lending";
        public const string CivicWageSchedule = "vd_pol_civic_wage_schedule";
        public const string CivicFoodRelief = "vd_pol_civic_food_relief";
        public const int StandardFoodSupply = 0, EmergencyFoodPriority = 1;
        public const int NoCivicPayroll = 0, LocalLeaderCivicPayroll = 1, KingPersonalCashCivicPayroll = 2, RoyalTreasuryCivicPayroll = 3, MunicipalGoldCivicPayroll = 4;
        public const int LocalConstruction = 0, CivilianConstruction = 1, CastleConstruction = 2,
            RingConstruction = 3, CoastalConstruction = 4, MilitaryConstruction = 5;
        public const string Army = "vd_pol_army";
        public const string Navy = "vd_pol_navy";
        public const string Arms = "vd_pol_arms";
        public const string War = "vd_pol_war";
        public const string Vassals = "vd_pol_vassals";
        public const string Overlord = "vd_pol_overlord";
        public const string VassalTax = "vd_pol_vassal_tax";

        // 税收体制：包税制、分成制、国库集中制
        public const int TaxFarming = 0, TaxShared = 1, TaxCentral = 2;
        // 领地制度：分封制、有限分封、中央直辖
        public const int Feudal = 0, LimitedFeudal = 1, DirectRule = 2;
        // 选官制度：世袭、宗室优先（原版）、唯才是举
        public const int Hereditary = 0, RoyalFirst = 1, Merit = 2;
        // 教化政策：因俗而治、顺其自然、同文同教
        public const int LocalCustoms = 0, NaturalCourse = 1, Uniformity = 2;
        // 海军方针：陆权优先、海陆并重、海权优先
        public const int LandPower = 0, BalancedForces = 1, SeaPower = 2;
        // 外交路线：和平主义、均势政策、扩张主义
        public const int Pacifism = 0, Balance = 1, Expansion = 2;
        // 附庸政策：自治特许、封臣契约、强制同化
        public const int Autonomy = 0, Contract = 1, Assimilation = 2;
        // 对宗主方针：争取自治、履行契约、忠诚臣属
        public const int SeekAutonomy = 0, Obligation = 1, Loyal = 2;
        // 兵制：贵族私兵、有限义务、均衡动员、中央军团
        public const int PrivateArmies = 0, LimitedLevy = 1, BalancedLevy = 2, CentralLegions = 3;
        // 军械拨款：自备军械、补缺换损、按例拨款、优先军备
        public const int SelfArmed = 0, Replacement = 1, RegularBudget = 2, ArmsFirst = 3;
        // 附庸贡赋：休养生息、按例纳贡、加重贡赋、竭泽而渔
        public const int NoTribute = 0, CustomaryTribute = 1, HeavyTribute = 2, RuinousTribute = 3;

        // 各项政策的处境和利益，单位和意识形态相同（三档政策的一段宽 2/3）
        // 兵和钱收归中央：掌权家族往集权挪，占着地方城的往分权挪
        const float CrownLean = 0.3f;
        // 拿主意的人的性格和心性：治国的要税收、领地集中，尚武的要兵、军械、扩张，外交的要和平
        const float PersonalityLean = 0.3f;
        // 政体：王室和宗室守住王位，永远不投废君主制；共和国的执政家族改君主制后成为王室；
        // 君主国的其他家族在共和制下有机会轮流执政
        const float HoldThrone = 10f;
        const float BecomeRoyal = 0.4f;
        const float TakeTurns = 0.2f;
        // 选官：地方势力要世袭守住自家的城，掌权家族要城主由朝廷定，受提拔的要唯才是举
        const float OfficeLocal = 0.2f;
        const float OfficeRuler = 0.3f;
        const float OfficePromoted = 0.3f;
        // 领地：离首都越远越想要分封（叛乱、攻城更容易改成分封），宗室想要分封宗室，君主国的王室也乐于分封宗室
        const float TerritoryFar = 0.3f;
        const float TerritoryCadet = 0.2f;
        const float TerritoryRoyal = 0.1f;
        // 教化：治理异族居民的势力要因俗而治（按城里异族居民的比例），掌权家族想统一（按全国的比例）
        const float CustomsForeign = 1f;
        const float CustomsUnify = 0.5f;
        // 海军：临海城越多越要海权
        const float NavyCoast = 1.2f;
        // 军械：打仗时都想多拨
        const float WorksNeed = 1f;
        const float ArmsFront = 0.6f;
        // 附庸政策：诚实、温和、和平的觉得强制同化不地道
        const float VassalsMild = 0.2f;

        // 原版的贡赋特质：上缴比例改由税收体制决定
        const string TributeLow = "tax_rate_tribute_low";
        const string TributeHigh = "tax_rate_tribute_high";
        const string TributeGroup = "tribute";
        // 议会关掉时按税收体制给国家加回原版贡赋特质，记一笔，重新打开时按特质换回税收体制
        const string KeyTributeRestored = "vd_tribute_restored";
        static readonly float[] TributeRates = { 0.25f, 0.5f, 0.75f };

        public static readonly List<Policy> All = new List<Policy>();
        static readonly Dictionary<string, Policy> _byId = new Dictionary<string, Policy>();

        public static Policy Get(string pId) => _byId.TryGetValue(pId, out Policy p) ? p : null;

        public static int Value(Kingdom pKingdom, string pId) => Get(pId).Get(pKingdom);

        static Actor V(ParliamentClan pc) => pc.voice;
        static bool Is(ParliamentClan pc, string pPersonality) => Parliament.Personality(pc.voice) == pPersonality;
        static float Crown(ParliamentClan pc) => pc.Local ? -CrownLean : CrownLean;

        public static void Init()
        {
            All.Clear();
            _byId.Clear();
            // 内政按 政体 → 选官 → 领地 → 税收 → 财政重心 → 教化 排，界面照这个顺序显示
            Add(new Policy
            {
                id = Form, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical, count = 2, icon = "ui/Icons/iconKings",
                threshold = 0.75f,
                // 王位空悬期间由局势决定政体
                proposable = k => !Integration.IsProvince(k) && !Situations.IsActive(k, Vacancy.Def),
                read = k => (int)Government.Form(k),
                write = (k, v) => Regime.Reform(k, (GovForm)v),
                lean = (k, pc) =>
                {
                    if (Government.IsRepublic(k)) return pc.ruling ? -BecomeRoyal : 0f;
                    return pc.ruling || pc.cadet ? -HoldThrone : TakeTurns;
                }
            });
            Add(new Policy
            {
                id = Office, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical, icon = "ui/Icons/iconLeaders",
                lean = (k, pc) => (pc.Local ? -OfficeLocal : OfficeRuler) + OfficePromoted * pc.promoted
            });
            Add(new Policy
            {
                id = Territory, tab = PolicyTab.Domestic, axis = PolicyAxis.Central, icon = "ui/Icons/iconVillages",
                // 附庸不分封，这一项对它没有意义
                shown = k => !DiplomacyOverhaul.Vassals.IsVassal(k),
                lean = (k, pc) => (Is(pc, "administrator") ? PersonalityLean : 0f) - TerritoryFar * pc.far
                    - (pc.cadet ? TerritoryCadet : 0f) - (pc.ruling && !Government.IsRepublic(k) ? TerritoryRoyal : 0f)
            });
            Add(new Policy
            {
                id = Tax, tab = PolicyTab.Domestic, axis = PolicyAxis.Central, icon = "ui/Icons/iconMoney", crown = true,
                lean = (k, pc) => (Is(pc, "administrator") ? PersonalityLean : 0f) + Crown(pc)
            });
            Add(new Policy
            {
                id = Arms, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical, count = 4, icon = "ui/Icons/iconReforge", load = 0.5f,
                shown = _ => Military.On,
                // 禁军是中央的兵，营建修在地方的城里；自家城缺得多的更想营建，前线城多的打仗时要军备
                lean = (k, pc) => (Is(pc, "militarist") ? PersonalityLean : 0f) + Crown(pc)
                    - WorksNeed * Works.NeedGap(k, pc) + ArmsFront * Works.FrontShare(k, pc)
            });
            Add(new Policy
            {
                id = Construction, tab = PolicyTab.Domestic, axis = PolicyAxis.Central,
                icon = "ui/Icons/iconVillages", count = 6, load = 0.15f,
                shown = k => Buildings.On,
                read = k =>
                {
                    if (!Settings.ParliamentEnabled) return LocalConstruction;
                    k.data.get(Construction, out int value, LocalConstruction);
                    return value >= LocalConstruction && value <= MilitaryConstruction ? value : LocalConstruction;
                },
                lean = ConstructionPreference
            });
            Add(new Policy
            {
                id = CivicPayroll, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical,
                icon = "ui/Icons/iconMoney", count = 5, load = 0.35f, threshold = 0.5f,
                shown = CanCivicPayroll,
                read = ReadCivicPayroll,
                write = (k, v) => { throw new InvalidOperationException("Civic payroll requires a passed Parliament vote."); },
                lean = CivicPayrollPreference
            });
            Add(new Policy
            {
                id = CivicRealmLending, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical,
                icon = "ui/Icons/iconMoney", count = 2, load = 0.25f, threshold = 0.5f,
                shown = CanCivicRealmLending, read = k => EffectiveCivicRealmLending(k) ? 1 : 0,
                write = (k, v) => { throw new InvalidOperationException("Realm lending requires a passed Parliament vote."); },
                lean = (k, pc) => pc.ruling ? -0.20f : 0.30f
            });
            Add(new Policy
            {
                id = CivicWageSchedule, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical,
                icon = "ui/Icons/iconMoney", count = 3, load = 0.45f, threshold = 0.5f,
                shown = CanCivicWageSchedule, read = EffectiveCivicWageSchedule,
                write = (k, v) => { throw new InvalidOperationException("Civic wage rates require a passed Parliament vote."); },
                lean = (k, pc) => pc.ruling ? -0.25f : 0.15f
            });
            Add(new Policy
            {
                id = CivicFoodRelief, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical,
                icon = "ui/Icons/iconMoney", count = 2, load = 0.20f, threshold = 0.5f,
                shown = CanCivicFoodRelief,
                read = EffectiveCivicFoodRelief,
                write = (k, v) => { throw new InvalidOperationException("Civic food relief requires a passed Parliament vote."); },
                lean = CivicFoodReliefPreference
            });
            Add(new Policy
            {
                id = ConstructionCredit.Policy, tab = PolicyTab.Domestic, axis = PolicyAxis.Radical,
                icon = "ui/Icons/iconMoney", count = 2, load = 0.20f, threshold = 0.5f,
                shown = ConstructionCredit.Enabled, read = ConstructionCredit.Mode,
                write = (k, v) => { throw new InvalidOperationException("Construction credit requires a passed Parliament vote."); },
                lean = (k, pc) => Treasury.Get(k) - Treasury.Reserve(k) >= 25 && k.countCities() >= 2 ? 0.45f : -0.45f
            });
            Add(new Policy
            {
                id = Customs, tab = PolicyTab.Domestic, axis = PolicyAxis.Central, icon = "ui/Icons/iconCulture",
                lean = (k, pc) => -CustomsForeign * pc.foreign + (pc.ruling ? CustomsUnify * Parliament.KingdomForeign(k) : 0f)
            });
            Add(new Policy
            {
                id = Army, tab = PolicyTab.Military, axis = PolicyAxis.Central, count = 4, icon = "ui/Icons/iconArmy", crown = true,
                // 兵制、海军方针和内政里的财政重心随军队大修一起关掉
                shown = _ => Military.On,
                lean = (k, pc) => (Is(pc, "militarist") ? PersonalityLean : 0f) + Crown(pc)
            });
            Add(new Policy
            {
                // 海军和守旧还是求变无关，只看临海城多不多
                id = Navy, tab = PolicyTab.Military, axis = PolicyAxis.Radical, icon = "ui/Icons/iconBoat", load = 0f,
                shown = _ => Military.On,
                lean = (k, pc) => NavyCoast * (pc.coast - 0.5f)
            });
            Add(new Policy
            {
                id = War, tab = PolicyTab.Diplomacy, axis = PolicyAxis.Radical, icon = "ui/Icons/iconWar", load = 0.5f,
                // 附庸不自己开战
                shown = k => !DiplomacyOverhaul.Vassals.IsVassal(k),
                lean = (k, pc) =>
                {
                    float v = 0f;
                    string personality = Parliament.Personality(pc.voice);
                    if (personality == "militarist") v += PersonalityLean;
                    else if (personality == "diplomat") v -= PersonalityLean;
                    if (Parliament.Has(V(pc), "hotheaded") || Parliament.Has(V(pc), "bloodlust")) v += PersonalityLean;
                    if (Parliament.Has(V(pc), "peaceful") || Parliament.Has(V(pc), "pacifist")) v -= PersonalityLean;
                    return v;
                }
            });
            Add(new Policy
            {
                id = Vassals, tab = PolicyTab.Diplomacy, axis = PolicyAxis.Central, icon = "ui/Icons/iconKingdomList",
                shown = k => DiplomacyOverhaul.Vassals.GetVassals(k).Count > 0,
                lean = (k, pc) => Parliament.Has(V(pc), "honest") || Parliament.Has(V(pc), "peaceful") || Parliament.Has(V(pc), "pacifist") ? -VassalsMild : 0f
            });
            Add(new Policy
            {
                // 附庸贡赋：多收的好处和逼反附庸的风险权衡出最划算的一档，意识形态只拉一半
                id = VassalTax, tab = PolicyTab.Diplomacy, axis = PolicyAxis.Central, count = 4, icon = "ui/Icons/iconMoney", load = 0.5f,
                shown = k => DiplomacyOverhaul.Vassals.GetVassals(k).Count > 0,
                lean = (k, pc) => Get(VassalTax).Center(Treasury.TributeBest(k, pc.voice))
            });
            Add(new Policy
            {
                id = Overlord, tab = PolicyTab.Diplomacy, axis = PolicyAxis.Central, icon = "ui/Icons/iconKingdom",
                shown = k => DiplomacyOverhaul.Vassals.IsVassal(k)
            });
            ShowTributeTraits(!Settings.ParliamentEnabled);
        }

        internal static bool RequiresPassedVote(string id) => id == CivicPayroll || id == CivicRealmLending || id == CivicWageSchedule || id == CivicFoodRelief || id == ConstructionCredit.Policy;

        // Reads do not initialize missing saves. Absence retains the previous relief preference.
        public static int EffectiveCivicFoodRelief(Kingdom kingdom)
        {
            var worlds = World.world?.kingdoms;
            if (worlds == null || !Config.game_loaded || SmoothLoader.isLoading() ||
                kingdom?.data == null || !kingdom.isAlive() || !kingdom.isCiv() ||
                kingdom.getID() <= 0 || !ReferenceEquals(worlds.get(kingdom.getID()), kingdom))
                return StandardFoodSupply;
            kingdom.data.get(CivicFoodRelief, out int mode, EmergencyFoodPriority);
            return mode == EmergencyFoodPriority ? EmergencyFoodPriority : StandardFoodSupply;
        }

        static Func<bool> reliefCapability;
        static bool checkedReliefCapability;
        static bool CanCivicFoodRelief(Kingdom kingdom)
        {
            if (!CanCivicPayroll(kingdom)) return false;
            if (!checkedReliefCapability)
            {
                checkedReliefCapability = true;
                var provider = AccessTools.TypeByName("DivineDynasties.CivilianEmployment.CivilianEmploymentMod");
                var method = provider?.GetMethod("IsNativeFoodReliefActive", System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly,
                    null, Type.EmptyTypes, null);
                if (method != null && method.ReturnType == typeof(bool) && !method.ContainsGenericParameters)
                    reliefCapability = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), method, false);
            }
            return reliefCapability != null && reliefCapability();
        }

        static float CivicFoodReliefPreference(Kingdom kingdom, ParliamentClan clan)
        {
            for (int i = 0; i < Math.Min(clan.cities.Count, 16); i++)
            {
                City city = clan.cities[i];
                if (city?.kingdom == kingdom && city.isAlive() && city.hasStockpiles() && city.getTotalFood() == 0)
                    return 0.5f;
            }
            if (Parliament.Has(clan.voice, "greedy")) return -0.5f;
            if (Is(clan, "administrator")) return 0.5f;
            return 0f;
        }

        // Enacted polity, not a payment command. Only Parliament's successful vote path writes it.
        public static int EffectiveCivicPayroll(Kingdom kingdom)
        {
            Policy policy = Get(CivicPayroll);
            int mode = policy == null ? NoCivicPayroll : policy.Get(kingdom);
            return mode == LocalLeaderCivicPayroll || mode == KingPersonalCashCivicPayroll ||
                mode == RoyalTreasuryCivicPayroll || mode == MunicipalGoldCivicPayroll ? mode : NoCivicPayroll;
        }

        static Func<bool> wageScheduleConsumer;
        static bool checkedWageScheduleConsumer;
        static bool CanCivicWageSchedule(Kingdom kingdom)
        {
            if (!CanCivicPayroll(kingdom) || EffectiveCivicPayroll(kingdom)==NoCivicPayroll) return false;
            if (!checkedWageScheduleConsumer)
            {
                checkedWageScheduleConsumer = true;
                var consumer=AccessTools.TypeByName("DivineDynasties.CivicPayroll.CivicPayrollMod");
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
                var method=consumer?.GetMethod("HasParliamentWageScheduleConsumer",flags,null,Type.EmptyTypes,null);
                if (method?.ReturnType==typeof(bool) && !method.ContainsGenericParameters)
                    wageScheduleConsumer=(Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),method,false);
            }
            return wageScheduleConsumer!=null && wageScheduleConsumer();
        }

        internal static bool CanShareWage(Kingdom kingdom)
        {
            int source=EffectiveCivicPayroll(kingdom);
            return (source==RoyalTreasuryCivicPayroll || source==MunicipalGoldCivicPayroll) &&
                CanMunicipalPayroll(kingdom) && CanRoyalTreasuryPayroll(kingdom);
        }

        public static int EffectiveCivicWageSchedule(Kingdom kingdom)
        {
            if (!CanCivicWageSchedule(kingdom)) return 0;
            kingdom.data.get(CivicWageSchedule, out int choice, 0);
            return choice==1 || (choice==2 && CanShareWage(kingdom)) ? choice : 0;
        }

        static bool checkedBankConsumer;
        static Func<bool> bankConsumer;
        static bool CanCivicRealmLending(Kingdom kingdom)
        {
            if (!CanCivicPayroll(kingdom)) return false;
            if (!checkedBankConsumer)
            {
                checkedBankConsumer=true;
                var provider=AccessTools.TypeByName("DivineDynasties.CivicPayroll.CivicPayrollMod");
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
                var method=provider?.GetMethod("HasCivicBanking",flags,null,Type.EmptyTypes,null);
                if (method?.ReturnType==typeof(bool) && !method.ContainsGenericParameters)
                    bankConsumer=(Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),method,false);
            }
            return bankConsumer!=null && bankConsumer();
        }

        public static bool EffectiveCivicRealmLending(Kingdom kingdom)
        {
            if (!CanCivicRealmLending(kingdom)) return false;
            kingdom.data.get(CivicRealmLending,out int option,0);
            return option==1;
        }

        static bool CanCivicPayroll(Kingdom kingdom)
        {
            if (!Settings.ParliamentEnabled || !Safety.On(Sys.Parliament) ||
                !Config.game_loaded || SmoothLoader.isLoading() || World.world == null ||
                World.world.map_stats == null || World.world.kingdoms == null ||
                kingdom == null || kingdom.data == null || !kingdom.isAlive() ||
                !kingdom.isCiv() || !kingdom.hasCities()) return false;
            long id = kingdom.getID();
            return id > 0 && ReferenceEquals(World.world.kingdoms.get(id), kingdom) &&
                !Integration.IsProvince(kingdom) && !Situations.IsActive(kingdom, Vacancy.Def);
        }

        internal static bool CanKingPersonalCash(Kingdom kingdom) =>
            CanCivicPayroll(kingdom) && HasEligibleCrownPayer(kingdom);

        static Func<bool> royalTreasuryConsumer;
        static bool checkedRoyalTreasuryConsumer;
        internal static bool CanRoyalTreasuryPayroll(Kingdom kingdom)
        {
            if (!CanCivicPayroll(kingdom) || !Safety.On(Sys.Economy) || !kingdom.hasCapital()) return false;
            if (!checkedRoyalTreasuryConsumer)
            {
                checkedRoyalTreasuryConsumer = true;
                var consumer = AccessTools.TypeByName("DivineDynasties.CivicPayroll.CivicPayrollMod");
                var method = consumer?.GetMethod("HasParliamentTreasuryConsumer", System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (method != null && method.ReturnType == typeof(bool) && !method.ContainsGenericParameters)
                    royalTreasuryConsumer = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),method,false);
            }
            return royalTreasuryConsumer != null && royalTreasuryConsumer();
        }

        static Func<bool> municipalConsumer;
        static bool checkedMunicipalConsumer;
        internal static bool CanMunicipalPayroll(Kingdom kingdom)
        {
            if (!CanCivicPayroll(kingdom) || !Safety.On(Sys.Economy)) return false;
            if (!checkedMunicipalConsumer)
            {
                checkedMunicipalConsumer = true;
                var consumer = AccessTools.TypeByName("DivineDynasties.CivicPayroll.CivicPayrollMod");
                var method = consumer?.GetMethod("HasParliamentMunicipalConsumer", System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (method != null && method.ReturnType == typeof(bool) && !method.ContainsGenericParameters)
                    municipalConsumer = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),method,false);
            }
            return municipalConsumer != null && municipalConsumer();
        }

        public static int CivicMunicipalWageReserve(City city)
        {
            if (city == null || city.data == null || !city.isAlive() || city.isGettingCaptured() ||
                city.getID() <= 0 || !ReferenceEquals(World.world?.cities?.get(city.getID()), city) ||
                !CanMunicipalPayroll(city.kingdom)) return int.MaxValue;
            int reserve = Armory.MunicipalSpendingReserve(city);
            return reserve < 0 ? int.MaxValue : reserve;
        }

        // Conservative existing Treasury reserve. This does not query an
        // unknown neighbor, originate tax, or make a binding payment quote.
        public static int CivicWageProtectedReserve(Kingdom kingdom)
        {
            if (!CanRoyalTreasuryPayroll(kingdom)) return int.MaxValue;
            int reserve = Treasury.Reserve(kingdom,true);
            return reserve < 0 ? int.MaxValue : reserve;
        }

        static bool HasEligibleCrownPayer(Kingdom kingdom)
        {
            if (!Government.IsKnownMonarchy(kingdom) || !kingdom.hasKing() || World.world.units == null)
                return false;
            Actor king = kingdom.king;
            if (king == null || king.data == null || !king.isAlive() || !king.isKingdomCiv() ||
                !ReferenceEquals(king.kingdom, kingdom)) return false;
            long id = king.getID();
            return id > 0 && ReferenceEquals(World.world.units.get(id), king);
        }

        static int ReadCivicPayroll(Kingdom kingdom)
        {
            if (!CanCivicPayroll(kingdom)) return NoCivicPayroll;
            int mode;
            kingdom.data.get(CivicPayroll, out mode, NoCivicPayroll);
            if (mode == LocalLeaderCivicPayroll) return LocalLeaderCivicPayroll;
            if (mode == RoyalTreasuryCivicPayroll)
                return CanRoyalTreasuryPayroll(kingdom) ? RoyalTreasuryCivicPayroll : NoCivicPayroll;
            if (mode == MunicipalGoldCivicPayroll)
                return CanMunicipalPayroll(kingdom) ? MunicipalGoldCivicPayroll : NoCivicPayroll;
            // The saved law survives a regime change, but cannot charge or fall through to a city leader.
            return mode == KingPersonalCashCivicPayroll && HasEligibleCrownPayer(kingdom)
                ? KingPersonalCashCivicPayroll : NoCivicPayroll;
        }

        static float CivicPayrollPreference(Kingdom kingdom, ParliamentClan clan)
        {
            if (Parliament.Has(clan.voice, "greedy")) return -0.5f;
            if (Is(clan, "administrator")) return clan.Local && CanMunicipalPayroll(kingdom) ? 0.375f : 0.5f;
            return 0f; // Other voices keep their existing political posture.
        }

        static float ConstructionPreference(Kingdom kingdom, ParliamentClan clan)
        {
            float front = Works.FrontShare(kingdom, clan);
            int preference;
            if (Is(clan, "militarist") && front >= 0.3f) preference = MilitaryConstruction;
            else if (clan.coast >= 0.6f && Value(kingdom, Navy) == SeaPower) preference = CoastalConstruction;
            else if (front >= 0.3f) preference = RingConstruction;
            else if (clan.Local && clan.far >= 0.5f) preference = LocalConstruction;
            else if (Is(clan, "administrator")) preference = CivilianConstruction;
            else preference = clan.ruling ? CastleConstruction : CivilianConstruction;
            return Get(Construction).Center(preference);
        }

        public static float ConstructionWeight(City city, string building, int policy)
        {
            bool tower = building == Buildings.Tower;
            bool barracks = building == Buildings.Barracks;
            bool civilian = building == Buildings.Market || building == Buildings.Windmill || building == Buildings.Temple;
            switch (policy)
            {
                case CivilianConstruction:
                    return civilian ? 1.25f : tower || barracks ? 0.8f : 1f;
                case CastleConstruction:
                    return tower && city.isCapitalCity() ? 1.45f : barracks && city.isCapitalCity() ? 1.15f : 1f;
                case RingConstruction:
                    return tower ? 1.35f : civilian ? 0.9f : 1f;
                case CoastalConstruction:
                    if (!tower && !barracks) return 1f;
                    foreach (Building b in city.buildings)
                        if (b != null && b.component_docks != null && !b.isRekt()) return tower ? 1.40f : 1.15f;
                    return 1f;
                case MilitaryConstruction:
                    return barracks ? 1.4f : tower ? 1.15f : civilian ? 0.9f : 1f;
                default:
                    return 1f;
            }
        }

        static void Add(Policy pPolicy)
        {
            All.Add(pPolicy);
            _byId[pPolicy.id] = pPolicy;
        }

        // 议会开着时从特质编辑器里拿掉原版的贡赋特质：编辑器列的是库的 list，dict 里留着，
        // 物种默认特质和旧存档里的特质照样能按 id 找到，再由 ConvertTribute 换成政策
        public static void ShowTributeTraits(bool pShow)
        {
            foreach (string id in new[] { TributeLow, TributeHigh })
            {
                KingdomTrait t = AssetManager.kingdoms_traits.get(id);
                if (t == null) continue;
                AssetManager.kingdoms_traits.list.Remove(t);
                if (pShow) AssetManager.kingdoms_traits.list.Add(t);
            }
            KingdomTraitGroupAsset group = AssetManager.kingdoms_traits_groups.get(TributeGroup);
            if (group == null) return;
            AssetManager.kingdoms_traits_groups.list.Remove(group);
            if (pShow) AssetManager.kingdoms_traits_groups.list.Add(group);
        }

        // 议会关掉：按税收体制加回原版贡赋特质，包税制是低贡物，国库集中制是高贡物
        public static void RestoreTribute(Kingdom pKingdom)
        {
            pKingdom.data.get(KeyTributeRestored, out bool done, false);
            if (done) return;
            pKingdom.data.get(Tax, out int value, -1);
            if (value == TaxFarming) pKingdom.addTrait(TributeLow, true);
            else if (value == TaxCentral) pKingdom.addTrait(TributeHigh, true);
            pKingdom.data.set(KeyTributeRestored, true);
        }

        // 议会重新打开：关着期间特质可能被改过，按现在的特质定税收体制
        static void TakeBackTribute(Kingdom pKingdom)
        {
            pKingdom.data.get(KeyTributeRestored, out bool done, false);
            if (!done) return;
            int value = pKingdom.hasTrait(TributeLow) ? TaxFarming : pKingdom.hasTrait(TributeHigh) ? TaxCentral : TaxShared;
            pKingdom.data.set(Tax, value);
            pKingdom.data.removeBool(KeyTributeRestored);
        }

        // 国家身上的原版贡赋特质（物种默认、旧存档）换成税收体制的初始值：
        // 原版精灵默认低贡物，羊族默认高贡物
        public static void ConvertTribute(Kingdom pKingdom)
        {
            TakeBackTribute(pKingdom);
            foreach (KingdomTrait t in new List<KingdomTrait>(pKingdom.getTraits()))
            {
                if (t.id != TributeLow && t.id != TributeHigh) continue;
                pKingdom.data.get(Tax, out int current, -1);
                if (current < 0) pKingdom.data.set(Tax, t.id == TributeLow ? TaxFarming : TaxCentral);
                pKingdom.removeTrait(t);
            }
        }

        public static float TributeRate(Kingdom pKingdom)
        {
            pKingdom.data.get(Tax, out int value, -1);
            if (value < 0)
            {
                // 还没换掉特质的新国家
                if (pKingdom.hasTrait(TributeLow)) return TributeRates[TaxFarming];
                if (pKingdom.hasTrait(TributeHigh)) return TributeRates[TaxCentral];
                value = TaxShared;
            }
            return TributeRates[value];
        }

        // ---------- 各项政策的数值 ----------
        // 三档选项的倍数按选项排：中间一档都是 1（照常）

        // 领地制度：叛乱、攻城改分封的概率，分封宗室、收归直辖的动机
        static readonly float[] GrantFactors = { 1.5f, 1f, 0.5f };
        static readonly float[] AppanageFactors = { 2f, 1f, 0.5f };
        static readonly float[] ReclaimFactors = { 0.5f, 1f, 2f };

        public static float FeudalChance(Kingdom pLord) => GrantFactors[Value(pLord, Territory)];
        public static float AppanageFactor(Kingdom pKingdom) => AppanageFactors[Value(pKingdom, Territory)];
        public static float ReclaimFactor(Kingdom pKingdom) => ReclaimFactors[Value(pKingdom, Territory)];

        // 教化政策：原版忠诚里文化、语言、宗教不同的扣分
        static readonly float[] ForeignLoyaltyFactors = { 0.5f, 1f, 1.5f };

        public static float ForeignLoyaltyFactor(Kingdom pKingdom) => ForeignLoyaltyFactors[Value(pKingdom, Customs)];

        // 海军方针：每个港口运输船的上限，陆上单位的伤害倍数
        public const string TransportBoat = "boat_type_transport";
        static readonly int[] TransportLimit = { 1, 2, 4 };
        public static readonly int MaxTransports = 4;
        static readonly float[] LandDamageFactors = { 1.15f, 1f, 0.85f };

        // 军队大修关掉时照原版：伤害不变，每个港口 1 艘运输船
        public static float LandDamageFactor(Kingdom pKingdom) => Military.On ? LandDamageFactors[Value(pKingdom, Navy)] : 1f;

        public static int TransportCap(Docks pDocks)
        {
            Kingdom k = pDocks?.building?.city?.kingdom;
            if (k == null || !k.isAlive() || !Military.On) return 1;
            return TransportLimit[Value(k, Navy)];
        }

        // 外交路线：停战期和敢挑的对手的倍数
        static readonly float[] WarTimeoutFactors = { 2f, 1f, 0.5f };
        static readonly float[] WarStrengthFactors = { 0.5f, 1f, 1.25f };

        public static float WarTimeoutFactor(Kingdom pKingdom) =>
            DiplomacyOverhaul.Vassals.IsVassal(pKingdom) ? 1f : WarTimeoutFactors[Value(pKingdom, War)];

        public static float WarStrengthFactor(Kingdom pKingdom) =>
            DiplomacyOverhaul.Vassals.IsVassal(pKingdom) ? 1f : WarStrengthFactors[Value(pKingdom, War)];

        // 附庸政策（宗主的）、对宗主方针（附庸自己的）：整合度每年的变动
        static readonly float[] VassalsDrift = { -1f, 0f, 0f };
        static readonly float[] OverlordDrift = { -1f, 0f, 1f };
        // 对宗主方针：独立密谋动机的倍数
        static readonly float[] IndependenceFactors = { 1.5f, 1f, 0.5f };

        public static float IntegrationDrift(Kingdom pVassal, Kingdom pLord) =>
            VassalsDrift[Value(pLord, Vassals)] + OverlordDrift[Value(pVassal, Overlord)];

        public static float IndependenceFactor(Kingdom pVassal) => IndependenceFactors[Value(pVassal, Overlord)];

        // 附庸贡赋（宗主的）：附庸国库的进账交给宗主的比例，和附庸对宗主的好感
        static readonly float[] VassalTaxRates = { 0f, 0.25f, 0.5f, 0.75f };
        static readonly int[] VassalTaxOpinions = { 20, 0, -60, -100 };

        // 原版没有附庸上贡：议会关掉时不上贡，也没有贡赋带来的好感变化
        public static float VassalTaxRate(Kingdom pLord) => Settings.ParliamentEnabled ? VassalTaxRates[Value(pLord, VassalTax)] : 0f;

        public static int VassalTaxOpinion(Kingdom pLord) => Settings.ParliamentEnabled ? VassalTaxOpinions[Value(pLord, VassalTax)] : 0;

        public static int VassalTaxOpinionOf(int pOption) => VassalTaxOpinions[pOption];

        // 选项悬停提示里的数字行：偏离照常的项才列，上缴比例和运输船上限每档都列
        public static List<(string key, string value)> Effects(Kingdom pKingdom, Policy pPolicy, int pOption)
        {
            var rows = new List<(string, string)>();
            bool republic = Government.IsRepublic(pKingdom);
            switch (pPolicy.id)
            {
                case Tax:
                    rows.Add((republic ? "vd_eff_tribute_republic" : "vd_eff_tribute", Percent(TributeRates[pOption])));
                    break;
                case CivicPayroll:
                    rows.Add(("vd_eff_civic_payroll", NeoModLoader.General.LM.Get(pPolicy.OptionKey(pOption) + "_effect")));
                    break;
                case Construction:
                    rows.Add(("vd_eff_construction", NeoModLoader.General.LM.Get(pPolicy.OptionKey(pOption) + "_effect")));
                    break;
                case Territory:
                    if (pOption == LimitedFeudal) break;
                    rows.Add(("vd_eff_grant", Change(GrantFactors[pOption])));
                    // 共和国没有王室，不分封宗室
                    if (!republic) rows.Add(("vd_eff_appanage", Change(AppanageFactors[pOption])));
                    rows.Add(("vd_eff_reclaim", Change(ReclaimFactors[pOption])));
                    break;
                case Customs:
                    if (pOption == NaturalCourse) break;
                    if (pOption == Uniformity) rows.Add(("vd_eff_uniformity", Percent(DiplomacyOverhaul.Assimilation.DomesticYearlyShare)));
                    rows.Add(("vd_eff_foreign_loyalty", Change(ForeignLoyaltyFactors[pOption])));
                    break;
                case Navy:
                    rows.Add(("vd_eff_transports", TransportLimit[pOption].ToString()));
                    if (LandDamageFactors[pOption] != 1f) rows.Add(("vd_eff_land_damage", Change(LandDamageFactors[pOption])));
                    break;
                case War:
                    if (pOption == Balance) break;
                    rows.Add(("vd_eff_war_timeout", Change(WarTimeoutFactors[pOption])));
                    rows.Add(("vd_eff_war_strength", Change(WarStrengthFactors[pOption])));
                    break;
                case Vassals:
                    if (pOption == Autonomy)
                    {
                        rows.Add(("vd_eff_vassal_opinion", Signed(DiplomacyOverhaul.Assimilation.AutonomyOpinion)));
                        rows.Add(("vd_eff_vassal_integration", Signed(VassalsDrift[pOption])));
                    }
                    else if (pOption == Assimilation)
                    {
                        rows.Add(("vd_eff_assimilation", Percent(DiplomacyOverhaul.Assimilation.VassalYearlyShare)));
                        rows.Add(("vd_eff_vassal_resent", Signed(DiplomacyOverhaul.Assimilation.ResentOpinion)));
                    }
                    break;
                case Army:
                    rows.Add(("vd_eff_guard_share", Percent(Guard.RateOf(pOption))));
                    break;
                case Arms:
                    rows.Add(("vd_eff_arms_budget", Percent(Armory.BudgetRate(pOption))));
                    if (Buildings.On) rows.Add(("vd_eff_works_budget", Percent(1f - Armory.BudgetRate(pOption))));
                    break;
                case VassalTax:
                    rows.Add(("vd_eff_vassal_tax", Percent(VassalTaxRates[pOption])));
                    if (VassalTaxOpinions[pOption] != 0) rows.Add(("vd_eff_vassal_opinion", Signed(VassalTaxOpinions[pOption])));
                    break;
                case Overlord:
                    if (pOption == Obligation) break;
                    rows.Add(("vd_eff_integration", Signed(OverlordDrift[pOption])));
                    rows.Add(("vd_eff_independence", Change(IndependenceFactors[pOption])));
                    break;
            }
            return rows;
        }

        static string Percent(float pValue) => UnityEngine.Mathf.RoundToInt(pValue * 100f) + "%";

        static string Signed(float pValue)
        {
            int v = UnityEngine.Mathf.RoundToInt(pValue);
            return v > 0 ? "+" + v : v.ToString();
        }

        // 倍数写成增减的百分比：×1.5 是 +50%，×0.5 是 -50%
        static string Change(float pFactor) => Signed((pFactor - 1f) * 100f) + "%";
    }

    // 城主上缴国王的比例由税收体制决定，不再看原版的贡赋特质；议会关掉时照原版
    [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.getTaxRateTribute))]
    static class Patch_TributeRate
    {
        static bool Prefix(Kingdom __instance, ref float __result)
        {
            if (!Settings.ParliamentEnabled || !Safety.On(Sys.Parliament)) return true;
            try
            {
                __result = Policies.TributeRate(__instance);
                return false;
            }
            catch (Exception e) { Safety.Fail(Sys.Parliament, "上缴比例", e); return true; }
        }
    }

    // 单位伤害的倍数：海军方针只管陆上单位，天命（王朝周期）管全国单位，欠饷管士兵，制式武器管拿着它的单位，几项相乘。
    // 属性重算是并行任务，不经过 Isolation 的任务兜底，出错会让这一帧所有单位的重算中断，所以自己兜住。
    // 原版属性没变时直接返回、不重算，单位窗口之类的地方会这样调用；这时再乘就叠在上次的结果上了
    [HarmonyPatch(typeof(Actor), "updateStats")]
    static class Patch_LandDamage
    {
        [SafeBy("只读一个字段存起来")]
        static void Prefix(Actor __instance, out bool __state) => __state = __instance.isStatsDirty();

        static void Postfix(Actor __instance, bool __state)
        {
            if (!__state) return;
            try
            {
                Kingdom k = __instance.kingdom;
                if (k == null || !k.isCiv()) return;
                float factor = __instance.asset.is_boat ? 1f : Policies.LandDamageFactor(k);
                factor *= 1f + Cycle.DamagePercent(k) / 100f;
                factor *= 1f + Situations.DamagePercent(k) / 100f;
                factor *= 1f - Treasury.Penalty(__instance);
                factor *= Armory.WeaponFactor(__instance);
                if (factor != 1f) __instance.stats["damage"] *= factor;
            }
            catch (Exception e) { Isolation.Report("单位伤害倍数", e); }
        }
    }

    // 海军方针：原版每个港口每种船最多 1 艘，写死在这几个方法里。运输船的上限换成政策给的数；
    // 「超额」只按最高的上限算，政策改小时已有的船不会被原版当成超额炸掉
    [HarmonyPatch(typeof(Docks), nameof(Docks.isFull))]
    static class Patch_DocksFull
    {
        static bool Prefix(Docks __instance, string pType, ref bool __result)
        {
            if (!Safety.On(Sys.Parliament)) return true;
            try
            {
                if (pType != Policies.TransportBoat) return true;
                __result = __instance.countBoatTypes(pType) >= Policies.TransportCap(__instance);
                return false;
            }
            catch (Exception e) { Safety.Fail(Sys.Parliament, "港口运输船满额", e); return true; }
        }
    }

    [HarmonyPatch(typeof(Docks), nameof(Docks.isOverfilled))]
    static class Patch_DocksOverfilled
    {
        static bool Prefix(Docks __instance, string pType, ref bool __result)
        {
            if (!Safety.On(Sys.Parliament)) return true;
            try
            {
                if (pType != Policies.TransportBoat) return true;
                __result = __instance.countBoatTypes(pType) > Policies.MaxTransports;
                return false;
            }
            catch (Exception e) { Safety.Fail(Sys.Parliament, "港口运输船超额", e); return true; }
        }
    }

    // 照抄原版造船，只把「这种船已经有 1 艘就不造」换成按上限
    [HarmonyPatch(typeof(Docks), nameof(Docks.buildBoatFromHere))]
    static class Patch_DocksBuildBoat
    {
        static bool Prefix(Docks __instance, City pCity, ref Actor __result)
        {
            if (!Safety.On(Sys.Parliament)) return true;
            Actor boat = null;
            try
            {
                __result = null;
                ActorAsset asset = __instance.building.asset.getRandomBoatAssetToBuild(pCity);
                if (asset == null) return false;
                int limit = asset.boat_type == Policies.TransportBoat ? Policies.TransportCap(__instance) : 1;
                if (__instance.countBoatTypes(asset.boat_type) >= limit) return false;
                if (!pCity.hasEnoughResourcesFor(asset.cost)) return false;
                if (__instance.tiles_ocean.Count == 0)
                {
                    __instance.recalculateOceanTiles();
                    return false;
                }
                WorldTile tile = __instance.tiles_ocean.GetRandom();
                if (!tile.region.island.goodForDocks()) return false;
                boat = World.world.units.createNewUnit(asset.id, tile);
                if (boat == null) return false;
                __instance.addBoatToDock(boat);
                pCity.spendResourcesForBuildingAsset(asset.cost);
                __result = boat;
                return false;
            }
            catch (Exception e)
            {
                Safety.Fail(Sys.Parliament, "港口造船", e);
                // 船已经造出来就不再交给原版，免得再造一艘
                __result = boat;
                return boat == null;
            }
        }
    }
}
