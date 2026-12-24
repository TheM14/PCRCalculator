using System;
using System.Collections.Generic;
using System.Linq;
namespace Elements.Battle {
 public static class Timing {
  [ThreadStatic] static int[][] plan;
  [ThreadStatic] static List<UnitCtrl> slots;
  [ThreadStatic] static PriorityQueue<int,int> pending;
  [ThreadStatic] static int ix,mask,at,held,last,stop,tail,observe,detail;
  [ThreadStatic] static int[] prev,prevState,started,lasttp,cast,ready;
  [ThreadStatic] static List<int[]> cuts;
  [ThreadStatic] public static bool BeamStop;
  public static void Reset(BattleSimulationRequest request){
   SetPlanRuntime.SetPending(request.SetPlan);slots=null;plan=request.AnimationTaps;
   ix=0;mask=0;at=int.MaxValue;last=-1;
   pending=new PriorityQueue<int,int>();cuts=new List<int[]>();
   BeamStop=false;
   stop=plan[0][0];tail=plan[0][1];detail=plan[0][2];observe=plan[0][3];
   prev=new int[5];prevState=new int[5];started=new int[5];lasttp=new int[5];cast=new int[5];ready=new int[5];
   mask=Pick(0);
  }
  static int Pick(int f){
   at=int.MaxValue;
   if(ix+1>=plan.Length)return tail;
   var cmd=plan[ix+1];
   if(cmd[1]>f){at=cmd[1];held=cmd[0];return 0;}
   return cmd[0];
  }
  static int Dmg(){return (int)PCRCaculator.Guild.GuildCalculator.Instance.totalDamageExcept.Expect;}
  static int[] Snapshot(int actor,int f) {
   var row=new int[45];
   row[0]=actor;row[1]=f;row[2]=Dmg();row[3]=mask;row[4]=(int)(long)slots[0].Hp;
   row[5]=(int)(long)slots[2].MagicStr;
   for(int j=0;j<5;j++) {
    row[6+j]=(int)(double)slots[j].Energy;row[11+j]=cast[j];row[16+j]=started[j];row[21+j]=ready[j];row[26+j]=prevState[j];
   }
   var boss=BattleManager.Instance.EnemyList[0];
   row[39]=(int)(double)boss.Energy;for(int j=0;j<5;j++)row[j+40]=(int)(long)slots[j].MagicStr;int c=31;
   foreach(var e in slots[2].SealDictionary){ if(c<=34){row[c++]=(int)e.Key;row[c++]=e.Value.Count;}}
   c=35;
   foreach(var e in boss.SealDictionary){ if(c<=38){row[c++]=(int)e.Key;row[c++]=e.Value.Count;}}
   return row;
  }
  public static void Ready(List<UnitCtrl> units){
   slots=units.Take(5).ToList();SetPlanRuntime.InstallPending(slots);
  }
  public static void Cut(UnitCtrl u){
   if(slots==null||u.IsSummonOrPhantom)return;
   int i=u.IsOther?5:slots.IndexOf(u),real=BattleManager.Instance.FrameCount,f=BattleHeaderController.CurrentFrameCount;
   if(i<0)return;
   if(ix>=observe)cuts.Add(Snapshot(i,f));else cuts.Add(new[]{i,f,Dmg(),mask});
   ix++;
   int next=Pick(f);
   for(int j=0;j<6;j++)if(((next^mask)&1<<j)!=0)pending.Enqueue(j,real+16+14*j);
   mask=next;
  }
  public static void Step(int real) {
   if(slots==null || BeamStop)return;
   while(pending.TryPeek(out int b,out int due) && real>=due) {
    pending.Dequeue();
    if(b==5)MyGameCtrl.Instance.IsAutoMode=!MyGameCtrl.Instance.IsAutoMode;
    else slots[b].pressing=!slots[b].pressing;
   }
   int f=BattleHeaderController.CurrentFrameCount;
   if (last==f)return;
   last=f;
   if(f>=at){
    for(int j=0;j<5;j++)if((held &1<<j)!=0) slots[j].pressing=true;
    if(held==32)MyGameCtrl.Instance.IsAutoMode=true;
    mask=held;at=int.MaxValue;
   }
   if(f<detail-620 && f<stop-620)return;
   for(int j=0;j<5;j++){
    var u=slots[j]; int tp=(int)(double)u.Energy,sk=u.CurrentSkillId,state=(int)u.CurrentState;
    if (prev[j]!=sk || prevState[j]!=state) {
      if(f>=detail && ix>=observe)cuts.Add(new[]{-2,f,j,sk,state,tp,Dmg()});
      prev[j]=sk;prevState[j]=state;
      if(sk>0) {cast[j]=sk;started[j]=f;}
    }
    if(tp>=1000 && lasttp[j]<1000) {
     ready[j]=f;
     if(f>=detail && ix>=observe)cuts.Add(new[]{-3,f,j,tp});
    }
    if (tp<1000)ready[j]=0;
    lasttp[j]=tp;
   }
   if(ix>=observe && f>=detail && f%20==0)cuts.Add(Snapshot(-4,f));
   if(f>=stop && f<5399) {cuts.Add(Snapshot(-1,f));BeamStop=true;}
  }
  public static void Read(BattleSimulationResponse r) {
   if(!BeamStop && slots!=null)cuts.Add(Snapshot(-1,BattleHeaderController.CurrentFrameCount));
   r.Cuts=cuts;r.EndHp=slots?.Select(x=>(long)x.Hp).ToArray();
  }
 }
}
