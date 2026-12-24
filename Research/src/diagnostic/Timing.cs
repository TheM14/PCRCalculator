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
        [ThreadStatic] public static int RemoveDef;
        [ThreadStatic] public static bool NoAttackDown;
        [ThreadStatic] public static int Part;
        public static bool Selected() {
            int f=BattleHeaderController.CurrentFrameCount;
            return Part==0 || Part==(f<1256 ? 1:f<2125 ? 2:f<3432 ? 3:f<4401 ? 4:5);
        }
        public static void Reset(BattleSimulationRequest request) {
            SetPlanRuntime.SetPending(request.SetPlan);
            queue=null; delay=request.InputDelay;
            int flag=delay < -100000 ? -100000-delay : 0;
            RemoveDef=flag%10000; NoAttackDown=(flag/10000)%2>0; Part=flag/20000;
            if (flag>0)delay=0;
            timers=request.ClockSwitches; index=0;
            cuts=request.RecordCuts ? new List<int[]>() : null;
            slots=null;
            taps=request.AnimationTaps;
            pending=taps==null ? null : new PriorityQueue<int,int>();
            ordinal=taps==null ? null : new int[6];
        }
        public static void Ready(List<UnitCtrl> units) {
            slots=units.Take(5).ToList();
            SetPlanRuntime.InstallPending(slots);
        }
        public static void Cut(UnitCtrl u) {
            if (slots==null || u.IsSummonOrPhantom) return;
            int real=BattleManager.Instance.FrameCount;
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
                cuts?.Add(new[]{-1-button,BattleHeaderController.CurrentFrameCount,real});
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
