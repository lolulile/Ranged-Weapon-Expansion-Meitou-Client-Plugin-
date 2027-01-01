// SPDX-License-Identifier: GPL-3.0-only
// Adapted 2027-01-01 from Lucius64's CrossbowEx.cpp (C) 2025-2026 Lucius.
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Linq.Expressions;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using static System.Reflection.Emit.OpCodes;

namespace Lolu.RangedWeaponExpansion;

public sealed partial class Plugin : IMod
{
    static readonly Type CS = typeof(CombatSystem);
    static readonly Type Bolt = CS.Assembly.GetType("Meitou.Simulation.Combat.Projectile", true)!;
    static readonly Type Flight = CS.Assembly.GetType("Meitou.Simulation.Combat.ProjectileFlight", true)!;
    static readonly Type Turret = CS.Assembly.GetType("Meitou.Simulation.Combat.TurretState", true)!;
    static GameDatabase db = null!;
    sealed class Shots
    {
        public readonly Dictionary<int,GameRecord> Records = [];
        public readonly HashSet<int> Live = [];
        public readonly List<int> Gone = [];
    }
    static ConditionalWeakTable<CombatSystem,Shots> shots = new();

    public void Initialize(ModContext context)
    {
        var h = context.Harmony;
        db = context.Data;
        shots = new();
        void Patch(Type t, string name, Type[] signature, string patch)
        {
            var method = AccessTools.DeclaredMethod(t,name,signature) ?? throw new MissingMethodException(name);
            h.Patch(method, transpiler:new HarmonyMethod(typeof(Plugin),patch));
        }
        try
        {
            h.UnpatchAll(context.Id);
            Patch(Flight,"Fly",[typeof(World),CS],nameof(SweepPatch));
            Patch(CS,"BoltHit",[typeof(World),Bolt.MakeByRefType(),typeof(int),typeof(bool)],nameof(HitPatch));
            Patch(CS,"HudAccuracy",[typeof(CharacterCold),typeof(StatsEnumerated)],nameof(FirePatch));
            Patch(CS,"ApplyFire",[typeof(World),typeof(Effect).MakeByRefType()],nameof(FirePatch));
            Patch(CS,"FireTurret",[typeof(World),Turret,typeof(int),typeof(CharacterCold),typeof(int),
                typeof(System.Numerics.Vector3),typeof(System.Numerics.Vector3)],nameof(FirePatch));
            InstallPanel(h);
            context.Log("Ranged Weapon Expansion v0.0.2 initialized: 7 hooks");
        }
        catch(Exception e)
        {
            h.UnpatchAll(context.Id);
            context.Log("Ranged Weapon Expansion disabled: "+e.Message);
            throw;
        }
    }

    static float Spread(float basis,float skill,float perception,int required) =>
        required < 1 ? 0 : MathF.Max(0,-basis*(perception*0.005f+skill*0.005f)/(required*0.01f)+basis);
    static float Aim(float basis,float skill,float perception,object source) =>
        Spread(basis,skill,perception,source is CrossbowInstance bow ? bow.Data.AccuracyPerfectSkill : ((GunData)source).AccuracyPerfectSkill);

    static void Remember(CombatSystem system,int id,object source)
    {
        string key = source is CrossbowInstance bow ? bow.Data.StringId : ((GunData)source).StringId;
        if(db.Find(key) is {} record) shots.GetOrCreateValue(system).Records[id]=record;
    }

    static DamagePacket Scale(GameRecord r,DamagePacket packet,bool robot,bool animal,string race)
    {
        float pierce=packet.Pierce*r.GetFloat(robot?"robot damage mult":animal?"animal damage mult":"human damage mult",1);
        foreach(var link in r.GetReferences("race damage"))
            if(link.TargetStringId==race) { pierce*=link.Values.Value0*0.01f; break; }
        float bleed=r.Floats.TryGetValue("bleed mult",out float mult)
            ? mult*(packet.BleedMultiplier/RangedFormulas.BoltBleed) : packet.BleedMultiplier;
        return packet with {
            Pierce=float.IsFinite(pierce)&&pierce>=0 ? pierce : packet.Pierce,
            BleedMultiplier=float.IsFinite(bleed)&&bleed>=0 ? bleed : packet.BleedMultiplier
        };
    }

    static void Adjust(ref DamagePacket packet,CombatSystem system,int id,CharacterCold victim)
    {
        if(victim.Race is {} race && shots.TryGetValue(system,out var state) && state.Records.TryGetValue(id,out var r))
            packet=Scale(r,packet,race.IsRobot,CharacterFacts.Animal(victim),race.StringId);
    }

    // Keep the original byref projectile on the stack. Remember its source at launch only.
    static IEnumerable<CodeInstruction> FirePatch(IEnumerable<CodeInstruction> instructions,MethodBase original)
    {
        var il=instructions.ToList();
        bool turret=original.Name=="FireTurret";
        int local=original.GetMethodBody()!.LocalVariables.Single(v=>v.LocalType==(turret?typeof(GunData):typeof(CrossbowInstance))).LocalIndex;
        int i=Enumerable.Range(0,il.Count).Single(j=>il[j].Calls(AccessTools.Method(typeof(RangedFormulas),"Deviation")));
        var load=CodeInstruction.LoadLocal(local);
        load.MoveLabelsFrom(il[i]);
        il[i]=new(Call,AccessTools.Method(typeof(Plugin),nameof(Aim)));
        il.Insert(i,load);
        if(original.Name!="HudAccuracy")
        {
            int k=Enumerable.Range(0,il.Count).Single(j=>il[j].Calls(AccessTools.Method(Flight,"Add",[Bolt.MakeByRefType()])));
            var first=new CodeInstruction(Dup).MoveLabelsFrom(il[k]);
            il.InsertRange(k,[first,new(Ldfld,AccessTools.Field(Bolt,"Id")),CodeInstruction.LoadLocal(local),new(Ldarg_0),
                new(Call,AccessTools.Method(typeof(Plugin),nameof(Register)))]);
        }
        return il;
    }
    static void Register(int id,object source,CombatSystem system)=>Remember(system,id,source);

    // Adjust the packet before Pass. Keep Pass's bool and its original branches intact.
    static IEnumerable<CodeInstruction> HitPatch(IEnumerable<CodeInstruction> instructions,MethodBase original)
    {
        var il=instructions.ToList();
        int k=Enumerable.Range(0,il.Count).Single(j=>il[j].operand is MethodInfo m && m.Name=="Pass" && m.DeclaringType?.Name=="CombatHitFilters");
        if(il[k-1].opcode!=Ldloca && il[k-1].opcode!=Ldloca_S) throw new InvalidProgramException("BoltHit packet");
        int victim=original.GetMethodBody()!.LocalVariables.Single(v=>v.LocalType==typeof(CharacterCold)).LocalIndex;
        il.InsertRange(k,[new CodeInstruction(Dup).MoveLabelsFrom(il[k]),new(Ldarg_0),new(Ldarg_2),
            new(Ldfld,AccessTools.Field(Bolt,"Id")),CodeInstruction.LoadLocal(victim),new(Call,AccessTools.Method(typeof(Plugin),nameof(Adjust)))]);
        return il;
    }

    // An avoided bolt continues flying. Drop its metadata only after the bolt leaves flight.
    static class Read<T>
    {
        public static readonly Func<T,int> Active=Build();
        static Func<T,int> Build()
        {
            var p=Expression.Parameter(typeof(T));
            return Expression.Lambda<Func<T,int>>(Expression.Condition(Expression.Field(p,"Stuck"),
                Expression.Constant(-1),Expression.Field(p,"Id")),p).Compile();
        }
    }
    static void Sweep<T>(CombatSystem system,List<T> bolts)
    {
        if(!shots.TryGetValue(system,out var s)||s.Records.Count==0) return;
        s.Live.Clear(); s.Gone.Clear();
        foreach(var p in bolts) s.Live.Add(Read<T>.Active(p));
        foreach(int id in s.Records.Keys) if(!s.Live.Contains(id)) s.Gone.Add(id);
        foreach(int id in s.Gone) s.Records.Remove(id);
    }
    static IEnumerable<CodeInstruction> SweepPatch(IEnumerable<CodeInstruction> instructions)
    {
        yield return new(Ldarg_2);
        yield return new(Ldarg_0);
        yield return new(Ldfld,AccessTools.Field(Flight,"_projectiles"));
        yield return new(Call,AccessTools.Method(typeof(Plugin),nameof(Sweep)).MakeGenericMethod(Bolt));
        foreach(var ins in instructions) yield return ins;
    }
}
