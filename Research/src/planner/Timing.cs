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
        [ThreadStatic] static bool pilot;
        [ThreadStatic] static int turn;
        [ThreadStatic] static int current;
        [ThreadStatic] static int[] path;
        [ThreadStatic] static int[][] back;
        public static void Reset(BattleSimulationRequest request) {
            SetPlanRuntime.SetPending(request.SetPlan);
            queue=null; delay=request.InputDelay;
            timers=request.ClockSwitches; index=0;
            cuts=request.RecordCuts ? new List<int[]>() : null;
            slots=null;
            taps=request.AnimationTaps;
            pilot=delay==-963;
            turn=0; current=0; ordinal=new int[6];
            if(pilot) {
                path=taps[0];
                current=path[0];
                back=taps.Skip(1).ToArray();
                taps=null;
            }
            pending=taps==null ? null : new PriorityQueue<int,int>();
            ordinal=taps==null && !pilot ? null : new int[6];
        }
        public static void Ready(List<UnitCtrl> units) {
            slots=units.Take(5).ToList();
            SetPlanRuntime.InstallPending(slots);
        }
        public static void Cut(UnitCtrl u) {
            if (slots==null || u.IsSummonOrPhantom) return;
            int real=BattleManager.Instance.FrameCount;
            if(pilot) {
                int frame=BattleHeaderController.CurrentFrameCount;
                int f=++turn;
                int target=current;
                int who = u.IsOther ? 5 : slots.IndexOf(u);
                int count=++ordinal[who];
                if(f<path.Length) target=path[f];
                else foreach(var a in back) {
                    if(a.Length==2 && frame>=a[0])target=a[1];
                    if(a.Length==3 && a[0]==who && a[1]==count)target=a[2];
                }
                var boss=MyGameCtrl.Instance.enemyUnitCtrl[0];
                var cut=new int[16];
                cut[0]=u.UnitId;cut[1]=frame;cut[2]=real;cut[3]=target;
                cut[4]=(int)(long)boss.Hp;cut[5]=(int)(double)boss.Energy;
                for(int i=0;i<5;i++){
                    cut[6+i]=(int)(double)slots[i].Energy;
                    cut[11+i]=(int)(long)slots[i].Hp;
                }
                cuts?.Add(cut);
                int change=current^target;
                if(change!=0){
                    pending??=new PriorityQueue<int,int>();
                    for(int i=0;i<6;i++) if((change&(1<<i))!=0)pending.Enqueue(i,real+24);
                }
                current=target;
                return;
            }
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
                if(!pilot)cuts?.Add(new[]{-1-button,BattleHeaderController.CurrentFrameCount,real});
            }
            if(queue!=null) while(queue.Count>0 && queue.Peek().Due<=real)
                SetPlanRuntime.NotifyUbStarted(queue.Dequeue().Owner);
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
