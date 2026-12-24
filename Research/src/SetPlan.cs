using System;
using System.Collections.Generic;
using System.Linq;

namespace Elements.Battle
{
    /// <summary>
    /// JSON request DTO for event-driven SET (UnitCtrl.pressing) changes.
    /// Put it as a property on BattleSimulationRequest:
    ///     public SetPlanDefinition SetPlan { get; set; }
    /// and copy it in BattleSimulationRequest.DeepClone().
    /// </summary>
    [Serializable]
    public sealed class SetPlanDefinition
    {
        public string Name { get; set; }
        public bool Enabled { get; set; } = true;
        public bool Verbose { get; set; } = false;

        /// <summary>When true, all player pressing flags are cleared before Initial is applied.</summary>
        public bool ResetAllPressings { get; set; } = false;

        public List<SetPlanInitialState> Initial { get; set; }
        public List<SetPlanRule> Rules { get; set; }

        public SetPlanDefinition Clone()
        {
            return new SetPlanDefinition
            {
                Name = Name,
                Enabled = Enabled,
                Verbose = Verbose,
                ResetAllPressings = ResetAllPressings,
                Initial = Initial == null
                    ? null
                    : Initial.Where(x => x != null).Select(x => x.Clone()).ToList(),
                Rules = Rules == null
                    ? null
                    : Rules.Where(x => x != null).Select(x => x.Clone()).ToList()
            };
        }
    }

    [Serializable]
    public sealed class SetPlanInitialState
    {
        public int? UnitId { get; set; }
        public int? Slot { get; set; }
        public bool Pressing { get; set; } = true;

        public SetPlanInitialState Clone()
        {
            return new SetPlanInitialState
            {
                UnitId = UnitId,
                Slot = Slot,
                Pressing = Pressing
            };
        }
    }

    [Serializable]
    public sealed class SetPlanRule
    {
        public string Id { get; set; }
        public bool Enabled { get; set; } = true;

        /// <summary>Only "UBStart" (alias "UBAnimationStart") is supported.</summary>
        public string Trigger { get; set; } = "UBStart";

        public int? OwnerUnitId { get; set; }
        public int? OwnerSlot { get; set; }

        /// <summary>
        /// 1-based ordinal of the owner's player UB. Null or 0 means every UB of the owner.
        /// </summary>
        public int? Ordinal { get; set; }

        public List<SetPlanAction> Actions { get; set; }

        public SetPlanRule Clone()
        {
            return new SetPlanRule
            {
                Id = Id,
                Enabled = Enabled,
                Trigger = Trigger,
                OwnerUnitId = OwnerUnitId,
                OwnerSlot = OwnerSlot,
                Ordinal = Ordinal,
                Actions = Actions == null
                    ? null
                    : Actions.Where(x => x != null).Select(x => x.Clone()).ToList()
            };
        }
    }

    [Serializable]
    public sealed class SetPlanAction
    {
        /// <summary>0-based player slots after StartByServer's searchAreaWidth/unitId sort.</summary>
        public List<int> TargetSlots { get; set; }

        /// <summary>UnitCtrl.UnitId values (resolved against the sorted player list).</summary>
        public List<int> TargetUnitIds { get; set; }

        /// <summary>Set, SetOn/On, SetOff/Off, Toggle. Defaults to Set using Value.</summary>
        public string Operation { get; set; } = "Set";

        /// <summary>Used when Operation is Set (or omitted). Defaults to true.</summary>
        public bool Value { get; set; } = true;

        public SetPlanAction Clone()
        {
            return new SetPlanAction
            {
                TargetSlots = TargetSlots == null ? null : TargetSlots.ToList(),
                TargetUnitIds = TargetUnitIds == null ? null : TargetUnitIds.ToList(),
                Operation = Operation,
                Value = Value
            };
        }
    }

    /// <summary>
    /// Per-thread runtime for event-driven SET changes. It only writes UnitCtrl.pressing;
    /// it never changes ChargeSkillTurn, IsAutoMode, Seman queues or time schedules.
    ///
    /// Wiring:
    /// 1. StartByServer: SetPlanRuntime.SetPending(req.SetPlan);
    /// 2. after MyGameCtrl.ApplyPendingServerSetState():
    ///        SetPlanRuntime.InstallPending(MyGameCtrl.Instance.playerUnitCtrl);
    /// 3. inside UnitCtrl.StartCutIn(), right after ++UbCounter:
    ///        SetPlanRuntime.NotifyUbStarted(this);
    /// </summary>
    public sealed class SetPlanRuntime
    {
        private const int MaxTraceEntries = 4000;
        private const int MaxPlayerLanes = 5;

        [ThreadStatic]
        private static SetPlanRuntime _active;

        [ThreadStatic]
        private static SetPlanDefinition _pending;

        private enum PressingOperation
        {
            Set,
            Toggle
        }

        private sealed class ResolvedAction
        {
            public int[] Slots;
            public PressingOperation Operation;
            public bool Value;
            public string Label;
        }

        private sealed class ResolvedRule
        {
            public string Id;
            public int OwnerSlot = -1;
            public int? Ordinal;
            public List<ResolvedAction> Actions = new List<ResolvedAction>();
        }

        private readonly List<UnitCtrl> _units;
        private readonly List<ResolvedRule> _rules = new List<ResolvedRule>();
        private readonly int[] _ubCounts;
        private readonly List<string> _trace = new List<string>();
        private readonly List<string> _errors = new List<string>();
        private readonly bool _verbose;
        private readonly string _name;

        private SetPlanRuntime(SetPlanDefinition plan, List<UnitCtrl> playerUnits)
        {
            _name = string.IsNullOrEmpty(plan.Name) ? "SetPlan" : plan.Name;
            _verbose = plan.Verbose;
            _units = new List<UnitCtrl>(playerUnits.Count);
            for (int i = 0; i < playerUnits.Count; i++)
            {
                _units.Add(playerUnits[i]);
            }

            _ubCounts = new int[_units.Count];

            try
            {
                if (plan.ResetAllPressings)
                {
                    for (int i = 0; i < _units.Count; i++)
                    {
                        UnitCtrl unit = _units[i];
                        if (unit == null)
                        {
                            continue;
                        }

                        bool oldValue = unit.pressing;
                        unit.pressing = false;
                        AddTrace("initial reset slot=" + i
                            + " unitId=" + unit.UnitId
                            + " pressing " + oldValue + "->False");
                    }
                }

                if (plan.Initial != null)
                {
                    for (int i = 0; i < plan.Initial.Count; i++)
                    {
                        SetPlanInitialState initial = plan.Initial[i];
                        if (initial == null)
                        {
                            continue;
                        }

                        int slot;
                        if (!TryResolveUnitSlot(initial.Slot, initial.UnitId, out slot))
                        {
                            AddError("initial item[" + i + "] cannot resolve UnitId="
                                + FormatNullable(initial.UnitId) + " Slot=" + FormatNullable(initial.Slot));
                            continue;
                        }

                        UnitCtrl unit = _units[slot];
                        bool oldValue = unit.pressing;
                        unit.pressing = initial.Pressing;
                        AddTrace("initial slot=" + slot
                            + " unitId=" + unit.UnitId
                            + " pressing " + oldValue + "->" + initial.Pressing);
                    }
                }

                if (plan.Rules != null)
                {
                    for (int i = 0; i < plan.Rules.Count; i++)
                    {
                        ResolveRule(plan.Rules[i], i);
                    }
                }
            }
            catch (Exception ex)
            {
                AddError("install exception: " + ex);
            }

            AddTrace("installed name=" + _name + " rules=" + _rules.Count
                + " units=" + _units.Count);
        }

        public static SetPlanRuntime Active
        {
            get { return _active; }
        }

        public string Name
        {
            get { return _name; }
        }

        public IReadOnlyList<string> Trace
        {
            get { return _trace; }
        }

        public IReadOnlyList<string> Errors
        {
            get { return _errors; }
        }

        /// <summary>Call from StartByServer before BattleManager.Init; clears any old plan on this worker thread.</summary>
        public static void SetPending(SetPlanDefinition plan)
        {
            _pending = plan;
            _active = null;
        }

        public static void Uninstall()
        {
            _pending = null;
            _active = null;
        }

        /// <summary>
        /// Call after MyGameCtrl.ApplyPendingServerSetState() has initialized pressing flags
        /// and after all player UnitCtrls exist.
        /// </summary>
        public static void InstallPending(List<UnitCtrl> playerUnits)
        {
            SetPlanDefinition plan = _pending;
            _pending = null;
            _active = null;

            if (plan == null || !plan.Enabled)
            {
                return;
            }

            if (playerUnits == null || playerUnits.Count == 0)
            {
                return;
            }

            _active = new SetPlanRuntime(plan, playerUnits);
        }

        /// <summary>
        /// Call once at the start of every real UB (inside UnitCtrl.StartCutIn, after ++UbCounter).
        /// Non-player and summon/phantom units are ignored.
        /// </summary>
        public static void NotifyUbStarted(UnitCtrl unit)
        {
            SetPlanRuntime runtime = _active;
            if (runtime != null)
            {
                runtime.HandleUbStarted(unit);
            }
        }

        public int[] GetUbCountsSnapshot()
        {
            int[] copy = new int[_ubCounts.Length];
            Array.Copy(_ubCounts, copy, _ubCounts.Length);
            return copy;
        }

        private void HandleUbStarted(UnitCtrl unit)
        {
            try
            {
                if (unit == null || unit.IsOther || unit.IsSummonOrPhantom)
                {
                    return;
                }

                int lane = -1;
                for (int i = 0; i < _units.Count && i < MaxPlayerLanes; i++)
                {
                    if (ReferenceEquals(_units[i], unit))
                    {
                        lane = i;
                        break;
                    }
                }

                if (lane < 0 || lane >= _ubCounts.Length)
                {
                    return;
                }

                int ordinal = ++_ubCounts[lane];
                int frame = BattleHeaderController.CurrentFrameCount;

                for (int i = 0; i < _rules.Count; i++)
                {
                    ResolvedRule rule = _rules[i];
                    if (rule.OwnerSlot >= 0 && rule.OwnerSlot != lane)
                    {
                        continue;
                    }

                    if (rule.Ordinal.HasValue && rule.Ordinal.Value != ordinal)
                    {
                        continue;
                    }

                    AddTrace("trigger frame=" + frame
                        + " ownerSlot=" + lane
                        + " ownerUnitId=" + unit.UnitId
                        + " ubOrdinal=" + ordinal
                        + " rule=" + rule.Id);

                    for (int a = 0; a < rule.Actions.Count; a++)
                    {
                        ResolvedAction action = rule.Actions[a];
                        for (int s = 0; s < action.Slots.Length; s++)
                        {
                            int targetSlot = action.Slots[s];
                            UnitCtrl target = _units[targetSlot];
                            if (target == null)
                            {
                                continue;
                            }

                            bool oldValue = target.pressing;
                            bool newValue = action.Operation == PressingOperation.Toggle
                                ? !oldValue
                                : action.Value;
                            target.pressing = newValue;

                            AddTrace("apply frame=" + frame
                                + " rule=" + rule.Id
                                + " targetSlot=" + targetSlot
                                + " targetUnitId=" + target.UnitId
                                + " pressing " + oldValue + "->" + newValue
                                + " action=" + action.Label);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AddError("NotifyUbStarted exception: " + ex);
            }
        }

        private void ResolveRule(SetPlanRule rule, int ruleIndex)
        {
            if (rule == null)
            {
                return;
            }

            if (!rule.Enabled)
            {
                return;
            }

            string ruleId = string.IsNullOrEmpty(rule.Id)
                ? "rule#" + ruleIndex
                : rule.Id;

            string trigger = string.IsNullOrEmpty(rule.Trigger)
                ? "UBStart"
                : rule.Trigger.Trim();
            if (!string.Equals(trigger, "UBStart", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(trigger, "UBAnimationStart", StringComparison.OrdinalIgnoreCase))
            {
                AddError("rule " + ruleId + ": unsupported Trigger '" + trigger
                    + "' (only UBStart is supported)");
                return;
            }

            int? ordinal = rule.Ordinal;
            if (ordinal.HasValue)
            {
                if (ordinal.Value < 0)
                {
                    AddError("rule " + ruleId + ": Ordinal must be >= 0 or null");
                    return;
                }

                if (ordinal.Value == 0)
                {
                    ordinal = null;
                }
            }

            int ownerSlot = -1;
            if (rule.OwnerSlot.HasValue || rule.OwnerUnitId.HasValue)
            {
                if (!TryResolveUnitSlot(rule.OwnerSlot, rule.OwnerUnitId, out ownerSlot))
                {
                    AddError("rule " + ruleId + ": cannot resolve owner UnitId="
                        + FormatNullable(rule.OwnerUnitId) + " Slot="
                        + FormatNullable(rule.OwnerSlot));
                    return;
                }
            }

            if (rule.Actions == null || rule.Actions.Count == 0)
            {
                AddError("rule " + ruleId + ": no Actions");
                return;
            }

            ResolvedRule resolved = new ResolvedRule
            {
                Id = ruleId,
                OwnerSlot = ownerSlot,
                Ordinal = ordinal
            };

            for (int i = 0; i < rule.Actions.Count; i++)
            {
                ResolvedAction action = ResolveAction(rule.Actions[i], ruleId, i);
                if (action != null)
                {
                    resolved.Actions.Add(action);
                }
            }

            if (resolved.Actions.Count == 0)
            {
                AddError("rule " + ruleId + ": all Actions are invalid");
                return;
            }

            for (int i = 0; i < resolved.Actions.Count; i++)
            {
                if (resolved.Actions[i].Slots.Length > 2)
                {
                    AddTrace("warning: rule " + ruleId + " action " + i
                        + " targets " + resolved.Actions[i].Slots.Length
                        + " SETs (designed operation normally uses 1 or 2)");
                }
            }

            _rules.Add(resolved);
        }

        private ResolvedAction ResolveAction(SetPlanAction action, string ruleId, int actionIndex)
        {
            string where = "rule " + ruleId + " action[" + actionIndex + "]";
            if (action == null)
            {
                AddError(where + ": null");
                return null;
            }

            List<int> slots = new List<int>();
            HashSet<int> seen = new HashSet<int>();

            if (action.TargetSlots != null)
            {
                for (int i = 0; i < action.TargetSlots.Count; i++)
                {
                    int slot = action.TargetSlots[i];
                    if (slot < 0 || slot >= _units.Count || slot >= MaxPlayerLanes
                        || _units[slot] == null)
                    {
                        AddError(where + ": invalid TargetSlots value " + slot);
                        continue;
                    }

                    if (seen.Add(slot))
                    {
                        slots.Add(slot);
                    }
                }
            }

            if (action.TargetUnitIds != null)
            {
                for (int i = 0; i < action.TargetUnitIds.Count; i++)
                {
                    int unitId = action.TargetUnitIds[i];
                    int slot = -1;
                    for (int s = 0; s < _units.Count && s < MaxPlayerLanes; s++)
                    {
                        if (_units[s] != null && _units[s].UnitId == unitId)
                        {
                            slot = s;
                            break;
                        }
                    }

                    if (slot < 0)
                    {
                        AddError(where + ": unknown TargetUnitIds value " + unitId);
                        continue;
                    }

                    if (seen.Add(slot))
                    {
                        slots.Add(slot);
                    }
                }
            }

            if (slots.Count == 0)
            {
                AddError(where + ": no valid targets (use TargetSlots and/or TargetUnitIds)");
                return null;
            }

            string rawOperation = string.IsNullOrEmpty(action.Operation)
                ? "Set"
                : action.Operation.Trim();
            PressingOperation operation;
            bool value = action.Value;

            switch (rawOperation.ToLowerInvariant())
            {
                case "set":
                    operation = PressingOperation.Set;
                    value = action.Value;
                    break;
                case "seton":
                case "on":
                case "true":
                case "enable":
                    operation = PressingOperation.Set;
                    value = true;
                    break;
                case "setoff":
                case "off":
                case "false":
                case "disable":
                    operation = PressingOperation.Set;
                    value = false;
                    break;
                case "toggle":
                    operation = PressingOperation.Toggle;
                    value = false;
                    break;
                default:
                    AddError(where + ": unknown Operation '" + rawOperation + "'");
                    return null;
            }

            string slotsText = string.Join(",", slots.Select(s => s.ToString()).ToArray());
            string label = rawOperation + "[" + slotsText + "]"
                + (operation == PressingOperation.Set ? "=" + value : string.Empty);

            return new ResolvedAction
            {
                Slots = slots.ToArray(),
                Operation = operation,
                Value = value,
                Label = label
            };
        }

        private bool TryResolveUnitSlot(int? slot, int? unitId, out int resolvedSlot)
        {
            resolvedSlot = -1;

            if (slot.HasValue)
            {
                if (slot.Value < 0 || slot.Value >= _units.Count || slot.Value >= MaxPlayerLanes
                    || _units[slot.Value] == null)
                {
                    return false;
                }

                if (unitId.HasValue && _units[slot.Value].UnitId != unitId.Value)
                {
                    return false;
                }

                resolvedSlot = slot.Value;
                return true;
            }

            if (!unitId.HasValue)
            {
                return false;
            }

            for (int i = 0; i < _units.Count && i < MaxPlayerLanes; i++)
            {
                if (_units[i] != null && _units[i].UnitId == unitId.Value)
                {
                    resolvedSlot = i;
                    return true;
                }
            }

            return false;
        }

        private static string FormatNullable(int? value)
        {
            return value.HasValue ? value.Value.ToString() : "null";
        }

        private void AddTrace(string message)
        {
            string line = "[SetPlan][" + _name + "] " + message;
            if (_trace.Count >= MaxTraceEntries)
            {
                _trace.RemoveAt(0);
            }

            _trace.Add(line);
            if (_verbose)
            {
                Console.WriteLine(line);
            }
        }

        private void AddError(string message)
        {
            string line = "[SetPlan][" + _name + "] ERROR: " + message;
            _errors.Add(line);
            if (_verbose)
            {
                Console.WriteLine(line);
            }
        }
    }
}
