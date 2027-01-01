// SPDX-License-Identifier: GPL-3.0-only
using System.Collections;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Production;
using static System.Reflection.Emit.OpCodes;

namespace Lolu.RangedWeaponExpansion;

public sealed partial class Plugin
{
    static TurretCatalog catalog=null!;
    static readonly Func<CharacterCold,StatsEnumerated,float> Effective =
        AccessTools.Method(CS,"Eff",[typeof(CharacterCold),typeof(StatsEnumerated)])
            .CreateDelegate<Func<CharacterCold,StatsEnumerated,float>>();
    static readonly AccessTools.FieldRef<object,int> Gunner =
        AccessTools.FieldRefAccess<int>(Turret,"Gunner");
    static readonly AccessTools.FieldRef<object,int> Generation =
        AccessTools.FieldRefAccess<int>(Turret,"GunnerGeneration");

    static void InstallPanel(Harmony h)
    {
        catalog=new TurretCatalog(db);
        var manning=CS.Assembly.GetType("Meitou.Simulation.Combat.TurretManning",true)!;
        var snapshot=AccessTools.DeclaredMethod(manning,"TurretPanelOf",[typeof(World),typeof(string)]);
        var game=typeof(ModContext).Assembly;
        var window=game.GetType("Meitou.Game.Ui.ProductionWindows",true)!;
        var lines=typeof(List<>).MakeGenericType(game.GetType("Meitou.Game.PlayerInterface+HudLine",true)!);
        var panel=AccessTools.DeclaredMethod(window,"AddGunLines",[typeof(MachineSnapshot),typeof(EfficiencyView),
            typeof(TurretPanelView),lines,game.GetType("Meitou.Game.Host.SpeedUnit",true)!]);
        h.Patch(snapshot,postfix:new HarmonyMethod(typeof(Plugin),nameof(Refresh)));
        h.Patch(panel,transpiler:new HarmonyMethod(typeof(Plugin),nameof(PanelPatch)));
    }

    // Read current effective stats on the simulation side. Never read a live world from the UI.
    static void Refresh(World world,IDictionary ____turrets,ref TurretPanelView? __result)
    {
        if(__result is not {} view) return;
        float skill=0;
        float? perception=null;
        if(view.Manned && ____turrets[view.Instance] is {} state)
        {
            int slot=Gunner(state);
            var table=world.Characters;
            if((uint)slot<(uint)table.HighWater && table.Previous[slot].Generation==Generation(state)
               && table.Cold(slot) is {Stats:not null,Medical:not null} user)
            {
                skill=Effective(user,StatsEnumerated.Turrets)/100f;
                perception=Effective(user,StatsEnumerated.Perception);
            }
        }
        __result=view with {UserSkill=skill,Perception=perception};
    }

    static float PanelAngle(float original,MachineSnapshot machine,TurretPanelView g)
    {
        if(!g.Manned || g.Perception is not float per) return g.Deviation;
        if(catalog.Get(machine.Record) is not {} turret) return original;
        return Spread(g.Deviation,g.UserSkill*100f,per,turret.Gun.AccuracyPerfectSkill);
    }
    static string Degrees(float value)=>value.ToString("F1",CultureInfo.InvariantCulture);

    static IEnumerable<CodeInstruction> PanelPatch(IEnumerable<CodeInstruction> instructions)
    {
        var il=instructions.ToList();
        var max=AccessTools.Method(typeof(MathF),"Max",[typeof(float),typeof(float)]);
        int at=Enumerable.Range(0,il.Count).Single(i=>il[i].Calls(max));
        if(il.Take(at).Count(x=>x.Calls(AccessTools.PropertyGetter(typeof(TurretPanelView),"Deviation")))!=1
           || !il[at+1].IsStloc()) throw new InvalidProgramException("AddGunLines: deviation");
        int index=il[at+1].LocalIndex();
        int fmt=Enumerable.Range(at+2,il.Count-at-2).Single(i=>il[i-1].IsLdloc() && il[i-1].LocalIndex()==index
            && il[i].opcode==Call && il[i].operand is MethodInfo m && m.ReturnType==typeof(string)
            && m.GetParameters() is [var p] && p.ParameterType==typeof(float));
        il[fmt].operand=AccessTools.Method(typeof(Plugin),nameof(Degrees));
        il.InsertRange(at+1,[new(Ldarg_0),new(Ldarg_2),new(Call,AccessTools.Method(typeof(Plugin),nameof(PanelAngle)))]);
        return il;
    }
}
