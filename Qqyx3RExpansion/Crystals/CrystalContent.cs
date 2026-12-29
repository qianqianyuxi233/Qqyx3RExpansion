using System;
using System.Collections.Generic;
using BlueprintCore.Blueprints.Configurators.Items;
using BlueprintCore.Blueprints.Configurators.Items.Ecnchantments;
using BlueprintCore.Blueprints.CustomConfigurators.Classes;
using BlueprintCore.Utils;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Loot;
using Kingmaker.Designers.Mechanics.EquipmentEnchants;
using Kingmaker.Enums.Damage;
using Qqyx3RExpansion.Psionics;
using ThreeR.Crystals;

namespace Qqyx3RExpansion.Crystals;

internal static class AugmentCrystalContent {
    private const string Prefix="ddd7639a11e04718862a31163b";
    private const int Weapon=1,Armor=2,Shield=4;
    private const string Vendor="a8c181f20ae888b4aa7227c2903207e4";
    private static bool ready;
    private static string Id(int i)=>Prefix+i.ToString("D6");

    private sealed class Spec {
        internal int FamilyNo,Target,Tier,Price,Daily,CasterLevel;
        internal CrystalFamily Family;
        internal DamageEnergyType Energy;
        internal string Key,Name,NameZh,Description,DescriptionZh;
    }
    private static IEnumerable<Spec> Catalog() {
        int[] assaultPrices={600,3000,6000};
        int[] drinkingPrices={400,1500,6000};
        int[] frenzyPrices={500,2000,6000};
        int[] screeningPrices={400,1000,3000};
        int[] arrowPrices={500,2500,5000};
        int[] protectionPrices={500,1500,3000};
        var energies=new [] {
            (DamageEnergyType.Acid,"acid","Acid","强酸","The target takes −1 AC for one round; repeated hits do not stack.","目标AC受到−1减值，持续一轮；重复命中不叠加。"),
            (DamageEnergyType.Cold,"cold","Cold","寒冷","The target's speed is reduced by 10 ft for one round (minimum 5 ft); repeated hits do not stack.","目标移速降低10尺，持续一轮（最低5尺）；重复命中不叠加。"),
            (DamageEnergyType.Electricity,"electricity","Electricity","电击","The target is dazzled for one round.","目标目眩一轮。"),
            (DamageEnergyType.Fire,"fire","Fire","火焰","The target takes an extra 1d6 fire damage in its next round; repeated hits do not give extra burns.","目标下一轮受到额外1d6火焰伤害；重复命中不产生额外灼烧。"),
            (DamageEnergyType.Sonic,"sonic","Sonic","音波","","")
        };
        for(int i=0;i<4;i++)for(int tier=1;tier<=3;tier++) {
            var e=energies[i];
            string damage=tier==1?"1":"1d6";
            yield return new Spec {
                FamilyNo=i,Target=Weapon,Tier=tier,Price=assaultPrices[tier-1],CasterLevel=5,Family=CrystalFamily.Assault,Energy=e.Item1,
                Key="assault_"+e.Item2,Name=e.Item3+" Assault Crystal",NameZh=e.Item4+"袭击晶体",
                Description="Weapon hits deal an additional "+damage+" "+e.Item3.ToLowerInvariant()+" damage. This bonus does not stack with the same energy damage already enchanted on the weapon. "+(tier==3?e.Item5:""),
                DescriptionZh="武器命中附加"+damage+"点"+e.Item4+"伤害；不与武器自身已有的同类能量附伤叠加。"+(tier==3?e.Item6:"")
            };
        }
        for(int tier=1;tier<=3;tier++) {
            int amount=CrystalMechanics.TierBonus(tier);
            yield return new Spec {FamilyNo=4,Target=Weapon,Tier=tier,Price=drinkingPrices[tier-1],CasterLevel=5,Daily=amount*10,Family=CrystalFamily.Drinking,
                Key="drinking",Name="Crystal of Life Drinking",NameZh="生命饮取晶体",
                Description=$"When this weapon deals hit point damage to a living creature, you heal {amount} hit points. Undead and constructs do not trigger it. Each crystal heals a maximum of {amount*10} points per rest; only actual healing is spent.",
                DescriptionZh=$"每当此武器对活体生物造成有效伤害，治疗自己{amount}点生命值。不死生物和构造体不触发。每枚晶体每次休息最多治疗{amount*10}点；仅扣除实际治疗量。"};
            yield return new Spec {FamilyNo=5,Target=Armor,Tier=tier,Price=frenzyPrices[tier-1],CasterLevel=11,Family=CrystalFamily.Frenzy,
                Key="frenzy",Name="Rubicund Frenzy",NameZh="血色狂怒晶体",
                Description=$"While a living wearer is below half maximum HP, gain a +{amount} morale bonus to weapon damage rolls and saving throws against fear.",
                DescriptionZh=$"活体穿戴者当前生命值低于最大值一半时，武器伤害掷骰与对抗恐惧的豁免检定获得+{amount}士气加值。"};
            int p=CrystalMechanics.ScreeningPenalty(tier);
            yield return new Spec {FamilyNo=6,Target=Armor,Tier=tier,Price=screeningPrices[tier-1],CasterLevel=5,Family=CrystalFamily.Screening,
                Key="screening",Name="Crystal of Screening",NameZh="屏蔽晶体",
                Description=$"Incorporeal creatures take a −{p} penalty on touch attacks against you.",
                DescriptionZh=$"虚体生物对穿戴者发动的触摸攻击受到−{p}减值。"};
            int ac=CrystalMechanics.ArrowBonus(tier);
            yield return new Spec {FamilyNo=7,Target=Shield,Tier=tier,Price=arrowPrices[tier-1],CasterLevel=5,Family=CrystalFamily.Arrows,
                Key="arrows",Name="Crystal of Arrow Deflection",NameZh="避矢晶体",
                Description=$"Gain a +{ac} bonus to AC against ranged weapon attacks."+(tier==3?" Deflect one qualifying projectile per round, using the normal Deflect Arrows cooldown.":""),
                DescriptionZh=$"对抗远程武器攻击时AC获得+{ac}加值。"+(tier==3?"每轮可如拨挡飞箭专长般拨挡一次符合条件的来袭武器弹道。":"")};
        }
        for(int i=0;i<5;i++)for(int tier=1;tier<=3;tier++) {
            var e=energies[i];
            int resistance=tier*5,pool=tier*25;
            yield return new Spec {FamilyNo=8+i,Target=Shield,Tier=tier,Price=protectionPrices[tier-1],CasterLevel=5,Daily=pool,Family=CrystalFamily.Protection,Energy=e.Item1,
                Key="protection_"+e.Item2,Name=e.Item3+" Protection Crystal",NameZh=e.Item4+"防护扣环",
                Description=$"Provides {resistance} {e.Item3.ToLowerInvariant()} resistance, not stacking with other resistance to the same energy. Once this crystal actually prevents {pool} damage, it is depleted until rest.",
                DescriptionZh=$"获得{resistance}点{e.Item4}抗力，不与其他同类抗力叠加。每枚晶体实际减免{pool}点伤害后耗尽，休息恢复。"};
        }
        var wave=new [] {
          (CrystalFamily.Fiendslayer, "fiendslayer", "Fiendslayer Crystal", "魔裔杀手晶体", 9,new[]{1000,3000,6000}),
          (CrystalFamily.Truedeath,"truedeath","Truedeath Crystal","真实死亡晶体",5,new[]{1000,5000,10000}),
          (CrystalFamily.Demolition,"demolition","Demolition Crystal","破坏晶体",11,new[]{1000,3000,6000}),
          (CrystalFamily.Phoenix,"phoenix","Phoenix Ash Threat","凤凰灰烬恶兆",5,new[]{500,2000,6000})
        };
        for(int i=0;i<wave.Length;i++)for(int tier=1;tier<=3;tier++){
            var (family,key,en,zh,cl,prices)=wave[i];
            string desc,zhdesc;
            if(i==0){
              desc="Deals an extra 1d6 weapon damage to evil outsiders. An evil wielder suffers one negative level while wielding the weapon."
                +(tier>=2?" Counts as good for overcoming damage reduction.":"")+(tier==3?" A confirmed critical hit prevents an evil outsider from teleporting for one round.":"");
              zhdesc="命中邪恶异界生物时额外造成1d6点武器伤害。邪恶持有者持用时承受1个负向等级；卸下即解除。"
                +(tier>=2?"此武器在克服伤害减免时视为善良。":"")+(tier==3?"对邪恶异界生物造成重击后，阻止其使用传送能力1轮。":"");
            } else if(i==1){
              desc="Deals an extra 1d6 weapon damage to undead."+(tier>=2?" Grants ghost touch.":"")+(tier==3?" Critical hits and precision damage ignore immunity granted solely by the undead creature type, not independent defenses.":"");
              zhdesc="命中不死生物时额外造成1d6点武器伤害。"+(tier>=2?"武器获得幽冥之触。":"")+(tier==3?"重击和精准伤害忽略仅由不死生物类型赋予的对应免疫，不穿透其他来源的防护。":"");
            } else if(i==2){
              desc="Deals an extra 1d6 weapon damage to constructs."+(tier>=2?" Counts as adamantine for overcoming a construct's damage reduction.":"")+(tier==3?" Critical hits and precision damage ignore immunity granted solely by the construct creature type, not independent defenses.":"");
              zhdesc="命中构装体时额外造成1d6点武器伤害。"+(tier>=2?"克服构装体的伤害减免时，此武器视为精金。":"")+(tier==3?"重击和精准伤害忽略仅由构装体类型赋予的对应免疫，不穿透其他来源的防护。":"");
            } else {
              int n=CrystalMechanics.TierBonus(tier);
              desc=$"An opponent damaged by this weapon takes {n} fire damage at the start of your next turn. Repeated hits do not stack.";
              zhdesc=$"被此武器造成伤害的敌人，在你的下一回合开始时受到{n}点火焰伤害。多次命中不叠加。";
            }
            yield return new Spec{FamilyNo=13+i,Target=Weapon,Family=family,Key=key,Name=en,NameZh=zh,Tier=tier,Price=prices[tier-1],CasterLevel=cl,Description=desc,DescriptionZh=zhdesc};
        }
    }

    internal static void Configure() {
        if(ready)return;
        CrystalMechanics.Configure();
        CrystalWaveTwo.Configure();
        var shop=SharedVendorTableConfigurator.For(BlueprintTool.GetRef<BlueprintSharedVendorTableReference>(Vendor));
        foreach(var spec in Catalog()) {
            string key="AugmentCrystal."+spec.Key+"."+spec.Tier;
            int index=spec.FamilyNo*10+spec.Tier;
            string suffix=spec.Tier==1?"Least":spec.Tier==2?"Lesser":"Greater";
            string zhSuffix=spec.Tier==1?"低级":spec.Tier==2?"次级":"高级";
            var name=PsionClass.L(key+".Name",spec.Name+" ("+suffix+")",spec.NameZh+"（"+zhSuffix+"）");
            var details=PsionClass.L(key+".Description",spec.Description+" Requires a "+(spec.Tier==1?"masterwork":spec.Tier==2?"permanent +1":"permanent +3")+" matching item. Caster level "+spec.CasterLevel+".",
                spec.DescriptionZh+" 需"+(spec.Tier==1?"精制":spec.Tier==2?"永久实际+1或以上":"永久实际+3或以上")+"的对应装备。物品施法者等级："+spec.CasterLevel+"。");
            var item=ItemConfigurator.New("QqyxCrystalItem."+spec.Key+"."+spec.Tier,Id(1000+index))
                .SetDisplayNameText(name).SetDescriptionText(details).SetCost(spec.Price).SetWeight(0f)
                .SetIcon(IconLoader.Load("Items/crystal_"+spec.Key+"_"+spec.Tier+".png")).Configure();

            var marker=new CrystalEffectMarker {Family=spec.Family,Tier=spec.Tier,Energy=spec.Energy};
            BlueprintItemEnchantment enchant;
            if(spec.Target==Weapon) {
                var wc=WeaponEnchantmentConfigurator.New("QqyxCrystalEnchant."+spec.Key+"."+spec.Tier,Id(2000+index)).AddComponent(marker);
                if(spec.Family==CrystalFamily.Truedeath && spec.Tier>=2)wc.AddComponent(new Kingmaker.Designers.Mechanics.Facts.WeaponReality{Reality=DamageRealityType.Ghost});
                if(spec.Family==CrystalFamily.Fiendslayer)wc.AddComponent(new FiendBearer());
                enchant=wc.Configure();
            }
            else {
                var config=ArmorEnchantmentConfigurator.New("QqyxCrystalEnchant."+spec.Key+"."+spec.Tier,Id(2000+index)).AddComponent(marker);
                // Greater arrow deflection is dynamically checked against the mounted fact in the native projectile hook.
                if(spec.Family==CrystalFamily.Protection) {
                    var fact=FeatureConfigurator.New("QqyxCrystalResistance."+spec.Key+"."+spec.Tier,Id(3000+index))
                        .SetDisplayName(name).SetDescription(details).SetHideInUI(true).SetHideInCharacterSheetAndLevelUp(true)
                        .AddComponent(new CrystalEnergyResistance { Type=spec.Energy, Value=spec.Tier*5,Pool=spec.Daily,UsePool=true,Capacity=spec.Daily })
                        .Configure();
                    config.AddComponent(new AddUnitFactEquipment { m_Blueprint=fact.ToReference<BlueprintUnitFactReference>() });
                }
                enchant=config.Configure();
            }
            enchant.m_EnchantName=name; enchant.m_Description=details; enchant.m_EnchantmentCost=0;
            CrystalApi.Register(item,(CrystalTargets)spec.Target,enchant,(CrystalGrade)(spec.Tier-1),spec.Daily);
            shop.AddComponent(new LootItemsPackFixed {name="$Vendor$Woljif$Crystal"+index,m_Item=new LootItem {
                m_Type=LootItemType.Item,m_Item=item.ToReference<BlueprintItemReference>()},m_Count=99});
        }
        shop.Configure();
        ready=true;
    }
}
