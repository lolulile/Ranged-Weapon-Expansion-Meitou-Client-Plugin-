using Meitou.Simulation.Construction;
using Meitou.Simulation.Production;
using Meitou.Modding;
using System.Numerics;
using System.Collections;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Tests.Combat;
using static Meitou.Tests.Combat.DuelFixture;

static class Scenarios
{
    const string Bow="1-rwe.mod", Gun="2-rwe.mod";
    static DamagePacket? seen;
    static bool Capture(ref DamagePacket packet,ref bool __result)
    { seen=packet; __result=false; return false; }
    public static void AddData(LoadOrder order)
    {
        var f=new FcsFile { Author="Lolulile" };
        foreach(bool turret in new[]{false,true})
        {
            var r=new FcsRecord {RecordType=turret?FcsRecordType.GunData:FcsRecordType.Crossbow,
                Id=turret?2:1,StringId=turret?Gun:Bow,Name="Test"};
            r.Ints["accuracy perfect skill"]=50;
            r.Floats["human damage mult"]=turret?3:2;
            r.Floats["animal damage mult"]=0.25f;
            r.Floats["robot damage mult"]=0;
            r.Floats["bleed mult"]=turret?0:1.5f;
            r.References["race damage"]=[new("3-rwe.mod",150,0,0)];
            f.Records.Add(r);
        }
        f.Records.Add(new FcsRecord {Id=3,StringId="3-rwe.mod",Name="Test race",RecordType=FcsRecordType.Race});
        foreach(int req in new[]{50,100,25,0})
        {
            var gun=new FcsRecord{Id=400+req,StringId=$"{400+req}-rwe.mod",Name="Gun",RecordType=FcsRecordType.GunData};
            gun.Ints["accuracy perfect skill"]=req;
            gun.Floats["accuracy deviation at 0 skill"]=10;
            var b=new FcsRecord{Id=100+req,StringId=$"{100+req}-rwe.mod",Name="Turret",RecordType=FcsRecordType.Building};
            b.References["gun turret"]=[new(gun.StringId,0,0,0)];
            f.Records.Add(gun);f.Records.Add(b);
        }
        string path=Path.GetFullPath("tests/bin/rwe.mod");
        using(var stream=File.Create(path)) FcsWriter.Write(f,stream);
        order.Entries.Add(new("rwe.mod",path));
    }
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception("FAIL "+label);
        Console.WriteLine("PASS "+label);
    }
    public static void Run(Type plugin,GameDatabase db)
    {
        var cs=typeof(CombatSystem);
        var bow=db.Find(Bow)!;
        var gun=db.Find(Gun)!;
        var harmony=new Harmony("RWE.Tests");
        var filters=cs.Assembly.GetType("Meitou.Simulation.Combat.CombatHitFilters")!;
        harmony.Patch(AccessTools.Method(filters,"Pass"),prefix:new HarmonyMethod(typeof(Scenarios),nameof(Capture)));
        var patched=Harmony.GetAllPatchedMethods().Where(m=>Harmony.GetPatchInfo(m).Transpilers.Count(t=>t.owner=="RangedWeaponExpansion_Meitou")==1).ToArray();
        Check(patched.Length==6,"six unique transpilers");
        float Spread(float a,float b,int req)=>(float)AccessTools.Method(plugin,"Spread").Invoke(null,[10f,a,b,req])!;
        Check(RangedFormulas.Deviation(10,30,20)==7.5f && Math.Abs(Spread(30,20,50)-5)<0.001,"base 7.5 vs enabled 5 degrees");
        foreach(int req in new[]{-1,0,1,50,100,120})
        foreach(float skill in new[]{0f,1f,25f,49f,50f,51f,100f,150f})
        foreach(float per in new[]{0f,1f,25f,50f,100f})
            if(Math.Abs(Spread(skill,per,req)-(req<1?0:10*Math.Max(0,1-(skill+per)/(2*req))))>0.001) throw new Exception("spread");
        Check(true,"240 spread cases");
        var packet=new DamagePacket(1,2,80,4,1,0.35f);
        DamagePacket Calc(GameRecord r,bool robot,bool animal,string race)=>
            (DamagePacket)AccessTools.Method(plugin,"Scale").Invoke(null,[r,packet,robot,animal,race])!;
        Check(Calc(bow,false,false,"3-rwe.mod")==packet with { Pierce=240,BleedMultiplier=.75f },"human x2 race x1.5 ammo x0.5");
        Check(Calc(bow,false,true,"other").Pierce==20,"animal x0.25 unmatched race");
        Check(Calc(bow,true,true,"3-rwe.mod").Pierce==0,"robot priority");
        Check(Calc(db.Find("3-rwe.mod")!,false,false,"other")==packet,"absent fields unchanged");
        using var w=NewWorld(77,1,out var sys);
        var a=Spawn(w,new Combatant(),new(1000,150,1000));
        var d=Spawn(w,new Combatant(),new(1013,150,1000));
        var stray=Spawn(w,new Combatant(),new(1012,150,1002));
        w.RunTick(); w.RunTick();
        var ac=w.Characters.Cold(a.Slot)!;
        var x=new CrossbowInstance(CrossbowData.From(bow),1,new CrossbowStats(80,80,120,1,2,10,100));
        var prop=typeof(Fighter).GetProperty("Crossbow")!;
        prop.SetValue(ac.Fighter,x);
        var hud=AccessTools.Method(cs,"HudAccuracy");
        var display=((float,float,float))hud.Invoke(null,[ac,StatsEnumerated.Crossbows])!;
        Check(display.Item1==10 && Math.Abs(display.Item3-9.8f)<0.001,"HUD calculation "+display);
        AccessTools.Method(cs,"ApplyFire").Invoke(sys,[w,new Effect{Source=a.Slot,Target=d.Slot,Arg=1}]);
        prop.SetValue(ac.Fighter,null);
        var tg=new TurretGun{Gun=GunData.From(gun),BuildingId="test",Damage=80};
        var tt=cs.Assembly.GetType("Meitou.Simulation.Combat.TurretState")!;
        var turret=Activator.CreateInstance(tt,["test",tg,new Vector3(1000,151,1000),0f,Quaternion.Identity,1f,null])!;
        AccessTools.Method(cs,"FireTurret").Invoke(sys,[w,turret,a.Slot,ac,d.Slot,new Vector3(1000,151,1000),Vector3.UnitX]);
        var flight=AccessTools.Field(cs,"_projectiles").GetValue(sys)!;
        var list=(IList)AccessTools.Field(flight.GetType(),"_projectiles").GetValue(flight)!;
        Check(list.Count==2,"two concurrent shots");
        void Hit(int i,bool intended,float expected,float bleed)
        {
            object p=list[i]!;
            p.GetType().GetField("Damage")!.SetValue(p,80f);
            seen=null;
            var landed=(bool)AccessTools.Method(cs,"BoltHit").Invoke(sys,[w,p,intended?d.Slot:stray.Slot,intended])!;
            Check(!landed && seen?.Pierce==expected && seen?.BleedMultiplier==bleed,$"shot {i} intended={intended} packet {seen} cancellation preserved");
        }
        Hit(1,true,240,0); Hit(0,false,160,1.5f); Hit(0,true,160,1.5f);
        harmony.UnpatchAll(harmony.Id);
        var victim=w.Characters.Cold(d.Slot)!;
        var med=victim.Medical!;
        float blood=med.Blood; float before=med.Parts.Sum(p=>p.Flesh);
        var active=list[0]!;
        active.GetType().GetField("Damage")!.SetValue(active,10f);
        bool hit=(bool)AccessTools.Method(cs,"BoltHit").Invoke(sys,[w,active,d.Slot,true])!;
        float loss=before-med.Parts.Sum(p=>p.Flesh);
        Check(hit && Math.Abs(loss-20)<0.001 && Math.Abs(blood-med.Blood-6)<0.001 && Math.Abs(med.Wounds.Single()-0.03f)<0.0001,$"uncancelled hit flesh loss={loss} blood loss={blood-med.Blood} wound={med.Wounds.Single()}");
        list.Clear();
        AccessTools.Method(flight.GetType(),"Fly").Invoke(flight,[w,sys]);
        var args=new object[]{packet,sys,0,victim};
        AccessTools.Method(plugin,"Adjust").Invoke(null,args);
        Check((DamagePacket)args[0]==packet,"expired projectile forgotten");
        float oldPer=ac.Stats!.Stored(StatsEnumerated.Perception),oldGun=ac.Stats.Stored(StatsEnumerated.Turrets);
        sys.TurretGuns=new TurretCatalog(db);
        var manning=AccessTools.Field(cs,"_turretManning").GetValue(sys)!;
        var states=(IDictionary)AccessTools.Field(manning.GetType(),"_turrets").GetValue(manning)!;
        var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.ProductionWindows")!;
        var add=AccessTools.Method(ui,"AddGunLines");
        var types=add.GetParameters();
        string Panel(TurretPanelView g,string record,string expected)
        {
            var rows=(IList)Activator.CreateInstance(types[3].ParameterType)!;
            var machine=new MachineSnapshot(g.Instance,record,[],null,null,null,0,1,1);
            add.Invoke(null,[machine,new EfficiencyView(1,1,1,1,false,1,1),g,rows,Activator.CreateInstance(types[4].ParameterType)]);
            object row=rows[1]!;
            var value=(string)row.GetType().GetProperty("Value")!.GetValue(row)!;
            var tips=(IReadOnlyList<(string,string)>)row.GetType().GetProperty("TooltipRows")!.GetValue(row)!;
            Check(rows.Count==4 && value==expected+"*" && tips[0].Item2=="10.0*" && tips[2].Item2==expected+"*",
                $"panel {g.Instance} skill={g.UserSkill*100} per={g.Perception} value={value} tooltip={tips[2].Item2} base={tips[0].Item2}");
            return value;
        }
        foreach(var (req,expected) in new[]{(50,"5.0"),(100,"7.5"),(25,"0.0"),(0,"0.0")})
        {
            string id="site"+req,record=$"{100+req}-rwe.mod";
            w.Buildings.Add(new BuildSite{Id=id,Record=record,Materials=[],Complete=true});
            TurretPanelView Snapshot()=>sys.TurretPanelOf(w,id)!.Value;
            Panel(Snapshot(),record,"10.0");
            var state=Activator.CreateInstance(tt,[id,sys.TurretGuns.Get(record)!,Vector3.Zero,0f,Quaternion.Identity,1f,null])!;
            states.Add(id,state);
            void Set(string name,object val)=>tt.GetField(name)!.SetValue(state,val);
            Set("Manned",true); Set("Gunner",a.Slot); Set("GunnerGeneration",a.Generation);
            Set("User",a.Slot); Set("UserGeneration",a.Generation); Set("UserSkill",.01f);
            ac.Stats![StatsEnumerated.Turrets]=30; ac.Stats[StatsEnumerated.Perception]=20;
            Panel(Snapshot(),record,expected);
            if(req==50)
            {
                var head=ac.Medical!.Parts.First(p=>p.Template.Type==BodyPartType.Head);
                float saved=head.Flesh;
                head.Flesh=0.25f*head.BaseHp;
                float skill=Meitou.Simulation.Bodies.StatGetter.Get(ac,StatsEnumerated.Turrets,false);
                float per=Meitou.Simulation.Bodies.StatGetter.Get(ac,StatsEnumerated.Perception,false);
                Check(skill<30 && per<20,"head injury reduces effective skill and perception");
                Panel(Snapshot(),record,(10f-(skill+per)*.1f).ToString("F1",System.Globalization.CultureInfo.InvariantCulture));
                head.Flesh=saved;
                ac.Stats[StatsEnumerated.Turrets]=10;
                Panel(Snapshot(),record,"7.0");
                var other=w.Characters.Cold(stray.Slot)!;
                other.Stats![StatsEnumerated.Turrets]=60; other.Stats[StatsEnumerated.Perception]=20;
                Set("Gunner",stray.Slot); Set("GunnerGeneration",stray.Generation);
                Panel(Snapshot(),record,"2.0");
                Set("GunnerGeneration",stray.Generation+1);
                Panel(Snapshot(),record,"10.0");
                Set("Manned",false);
                Panel(Snapshot(),record,"10.0");
            }
            states.Remove(id);
        }
        ac.Stats[StatsEnumerated.Perception]=oldPer; ac.Stats[StatsEnumerated.Turrets]=oldGun;
        new Harmony("RangedWeaponExpansion_Meitou").UnpatchAll("RangedWeaponExpansion_Meitou");
        Check(patched.All(m=>Harmony.GetPatchInfo(m)?.Transpilers.All(t=>t.owner!="RangedWeaponExpansion_Meitou")!=false),"unpatch");
        prop.SetValue(ac.Fighter,x);
        var off=((float,float,float))hud.Invoke(null,[ac,StatsEnumerated.Crossbows])!;
        Check(Math.Abs(off.Item3-9.9f)<0.001,"restored HUD "+off);
    }
}
