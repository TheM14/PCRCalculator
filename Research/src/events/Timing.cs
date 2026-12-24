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
        public static void Reset(BattleSimulationRequest request) {
            SetPlanRuntime.SetPending(request.SetPlan);
            queue=null; delay=request.InputDelay;
            timers=request.ClockSwitches; index=0;
            cuts=request.RecordCuts ? new List<int[]>() : null;
            slots=null;
        }
        public static void Ready(List<UnitCtrl> units) {
            slots=units.Take(5).ToList();
            SetPlanRuntime.InstallPending(slots);
        }
        public static void Cut(UnitCtrl u) {
            if (slots==null || u.IsSummonOrPhantom) return;
            int real=BattleManager.Instance.FrameCount;
            cuts?.Add(new[]{u.UnitId,BattleHeaderController.CurrentFrameCount,real});
            if(u.IsOther||SetPlanRuntime.Active==null) return;
            if(delay==0) SetPlanRuntime.NotifyUbStarted(u);
            else (queue??=new Queue<(int,UnitCtrl)>()).Enqueue((real+delay,u));
        }
        public static void Step(int real) {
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
