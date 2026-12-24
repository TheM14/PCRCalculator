using System;
using System.Collections.Generic;
using System.Linq;
namespace Elements.Battle {
    // Observation plus input latency. Delay counts real battle updates including UB pauses.
    public static class Timing {
        [ThreadStatic] static Queue<(int Due,UnitCtrl Owner)> queue;
        [ThreadStatic] static int delay;
        [ThreadStatic] static int[][] timers;
        [ThreadStatic] static int index;
        [ThreadStatic] static List<int[]> cuts;
        [ThreadStatic] static List<UnitCtrl> slots;
        // Independent validation path. One distinct physical button press per row.
        [ThreadStatic] static int[][] taps;
        [ThreadStatic] static int[] ordinal;
        [ThreadStatic] static PriorityQueue<int,int> pending;
        // D3 candidate generation only. Only selects future SET/AUTO states in UB pauses.
// Each manual action releases one character via the ordinary SET button.
[ThreadStatic] static int[][] agenda;
[ThreadStatic] static bool[] used;
[ThreadStatic] static int current;
[ThreadStatic] static int wake;
[ThreadStatic] static int enable;
[ThreadStatic] static int tolerance;
[ThreadStatic] static int tail;
static int Choice(int frame) {
    wake=int.MaxValue;
    int k=1;
    for(;k<agenda.Length && used[k];k++){}
    if(k>=agenda.Length)return tail;
    var a=agenda[k];
    int i=a[0],mode=a[1];
    if(i==5)return 0;
    if(mode==1)return 32;
    if(mode>1 && mode>frame){
        wake=mode;
        enable=1<<i;
        return 0;
    }
    int m=1<<i;
    if (tolerance>=0 && (int)(double)slots[i].Energy<1000) {
        for(int r=k+1;r<agenda.Length;r++){
            if(used[r])continue;
            if(agenda[r][0]==5||agenda[r][1]!=0||agenda[r][2]>Math.Max(frame,a[2])+tolerance)break;
            int j=agenda[r][0];
            if(j==i)break;
            m|=1<<j;
        }
    }
    return m;
}
static void NextUB(UnitCtrl u,int real){
    int frame=BattleHeaderController.CurrentFrameCount;
    int i=u.IsOther ? 5 : slots.IndexOf(u);
    if(i<0)return;
    for(int k=1;k<agenda.Length;k++)if(!used[k]&&agenda[k][0]==i){
        used[k]=true;break;
    }
    int next=Choice(frame);
    var cut=new int[10];
    cut[0]=i;cut[1]=frame;cut[2]=current;cut[3]=next;
    cut[4]=(int)PCRCaculator.Guild.GuildCalculator.Instance.totalDamageExcept.Expect;
    for(int j=0;j<5;j++)cut[5+j]=(int)(double)slots[j].Energy;
    cuts.Add(cut);
    int changed=current^next;
    current=next;
    for(int j=0;j<6;j++)if((changed & 1<<j)!=0)pending.Enqueue(j,real+16+14*j);
}
public static void Reset(BattleSimulationRequest request) {
            SetPlanRuntime.SetPending(request.SetPlan);
            queue=null; delay=request.InputDelay;
            timers=request.ClockSwitches; index=0;
            cuts=request.RecordCuts ? new List<int[]>() : null;
            slots=null;
            taps=request.AnimationTaps;
agenda=null;
if(delay==-1313){
    delay=0; agenda=taps; taps=null; current=agenda[0][0]; tolerance=agenda[0][1]; tail=agenda[0][2];
    used=new bool[agenda.Length]; wake=agenda[0][3]>0 ? agenda[0][3] : int.MaxValue;
    enable=1<<agenda[1][0]; pending=new PriorityQueue<int,int>(); ordinal=null;
    return;
}
            pending=taps==null ? null : new PriorityQueue<int,int>();
            ordinal=taps==null ? null : new int[6];
        }
        public static void Ready(List<UnitCtrl> units) {
            slots=units.Take(5).ToList();
            SetPlanRuntime.InstallPending(slots);
        }
        public static void Cut(UnitCtrl u) {
            if (slots==null || u.IsSummonOrPhantom) return;
            int real=BattleManager.Instance.FrameCount; if(agenda!=null){NextUB(u,real);return;}
            cuts?.Add(new[]{u.UnitId,BattleHeaderController.CurrentFrameCount,real});
            if(taps!=null) {
                int j=u.IsOther ? 5 : slots.IndexOf(u);
                if (j>=0) {
                    int n=++ordinal[j];
                    foreach(var tap in taps) if (tap[0]==j && tap[1]==n)
                        pending.Enqueue(tap[3],real+tap[2]);
                }
            }
            if(u.IsOther||SetPlanRuntime.Active==null) return;
            if(delay==0) SetPlanRuntime.NotifyUbStarted(u);
            else (queue??=new Queue<(int,UnitCtrl)>()).Enqueue((real+delay,u));
        }
        public static void Step(int real) {
            if(pending!=null) while(pending.TryPeek(out int button,out int at)&& at<=real) {
                pending.Dequeue();
                if(button==5)MyGameCtrl.Instance.IsAutoMode=!MyGameCtrl.Instance.IsAutoMode;
                else slots[button].pressing=!slots[button].pressing;
                if (agenda==null) cuts?.Add(new[]{-1-button,BattleHeaderController.CurrentFrameCount,real});
            }
            if(queue!=null) while(queue.Count>0 && queue.Peek().Due<=real)
                SetPlanRuntime.NotifyUbStarted(queue.Dequeue().Owner);
            if(agenda!=null) {
 int f=BattleHeaderController.CurrentFrameCount;
 if(f>=wake && slots!=null) {
   for(int j=0;j<5;j++)if((enable & 1<<j)!=0)slots[j].pressing=true;
   current=enable; cuts.Add(new[]{-1,f,enable}); wake=int.MaxValue;
 }
 return;
}
if(timers==null || index>=timers.Length || slots==null)return;
            int frame=BattleHeaderController.CurrentFrameCount;
            while(index<timers.Length && timers[index][0]<=frame) {
                var r=timers[index++];
                for(int j=0;j<slots.Count;j++) if((r[1]&(1<<j))!=0)slots[j].pressing=!slots[j].pressing;
                if((r[1]&32)!=0)MyGameCtrl.Instance.IsAutoMode=!MyGameCtrl.Instance.IsAutoMode;
                cuts?.Add(new[]{-r[1],frame,real});
            }
        }
        public static void Read(BattleSimulationResponse r) {
            r.EndHp=slots?.Select(u=>(long)u.Hp).ToArray();
            r.Cuts=cuts;
            r.PlanTrace=SetPlanRuntime.Active?.Trace;
            r.PlanErrors=SetPlanRuntime.Active?.Errors;
        }
    }
}
