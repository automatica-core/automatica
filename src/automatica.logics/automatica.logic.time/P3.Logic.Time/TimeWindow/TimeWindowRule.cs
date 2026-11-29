using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Automatica.Core.Base.IO;
using Automatica.Core.EF.Models;
using Automatica.Core.Logic;
using Microsoft.Extensions.Logging;
using P3.Logic.Time.AlarmClock;
using P3.Logic.Time.PulseAt;

namespace P3.Logic.Time.TimeWindow
{
    /// <summary>
    /// Time window: O = 1 from start + start offset until end + end offset, every day.
    /// An end before the start runs over midnight, start = end is an empty window.
    /// Times are hh:mm[:ss] or a linked date-time (its local time of day, like the sun driver's Sunset).
    /// O is sent when it changes and once after (re)start, so a restart or power cut never leaves it wrong.
    /// </summary>
    public class TimeWindowRule : Automatica.Core.Logic.Logic
    {
        // parameters (and replayed links) arrive right after Start: wait for them before the first evaluation
        internal const double SettleMilliseconds = 2000;

        private readonly object _sync = new();
        private readonly RuleInterfaceInstance _output;
        private System.Timers.Timer _timer;
        private bool _started;
        private bool? _state;

        private TimeSpan _start = AlarmEntries.ParseTime(TimeWindowLogicFactory.DefaultStart)!.Value;
        private TimeSpan _end = AlarmEntries.ParseTime(TimeWindowLogicFactory.DefaultEnd)!.Value;
        internal double StartOffsetMinutes;
        internal double EndOffsetMinutes;

        public TimeWindowRule(ILogicContext context) : base(context)
        {
            _output = context.RuleInstance.RuleInterfaceInstance.SingleOrDefault(a => a.This2RuleInterfaceTemplate == TimeWindowLogicFactory.Output);
        }

        protected override Task<bool> Start(RuleInstance instance, CancellationToken token = default)
        {
            lock (_sync)
            {
                _timer = new System.Timers.Timer { AutoReset = false };
                _timer.Elapsed += _timer_Elapsed;
                _started = true;
                // a restart sends O again, whatever it was before
                _state = null;
                Settle();
            }
            return base.Start(instance, token);
        }

        protected override Task<bool> Stop(RuleInstance instance, CancellationToken token = default)
        {
            lock (_sync)
            {
                _started = false;
                if (_timer != null)
                {
                    _timer.Elapsed -= _timer_Elapsed;
                    _timer.Dispose();
                    _timer = null;
                }
            }
            return base.Stop(instance, token);
        }

        protected override void ParameterValueChanged(RuleInterfaceInstance instance, IDispatchable source, object value)
        {
            var template = instance.This2RuleInterfaceTemplate;
            lock (_sync)
            {
                if (template == TimeWindowLogicFactory.ParamStart)
                {
                    _start = ParseTime(value, _start);
                }
                else if (template == TimeWindowLogicFactory.ParamEnd)
                {
                    _end = ParseTime(value, _end);
                }
                else if (template == TimeWindowLogicFactory.ParamStartOffset)
                {
                    StartOffsetMinutes = ParseMinutes(value);
                }
                else if (template == TimeWindowLogicFactory.ParamEndOffset)
                {
                    EndOffsetMinutes = ParseMinutes(value);
                }
                Settle();
            }
            base.ParameterValueChanged(instance, source, value);
        }

        protected override IList<ILogicOutputChanged> InputValueChanged(RuleInterfaceInstance instance, IDispatchable source, object value)
        {
            return new List<ILogicOutputChanged>();
        }

        private TimeSpan ParseTime(object value, TimeSpan current)
        {
            if (PulseAtRule.TryTimeOfDateTime(value, Context.TimeProvider.LocalTimeZone, out var linked))
            {
                return linked;
            }
            var parsed = AlarmEntries.ParseTime(value?.ToString());
            if (parsed == null)
            {
                Context.Logger.LogWarning($"Time window {Context.RuleInstance?.Name}: invalid time {value} ignored");
                return current;
            }
            return parsed.Value;
        }

        private static double ParseMinutes(object value)
        {
            var minutes = TimeValue.ToDouble(value) ?? 0;
            return double.IsInfinity(minutes) ? 0 : minutes;
        }

        private void Settle()
        {
            if (!_started || _timer == null)
            {
                return;
            }
            _timer.Stop();
            _timer.Interval = SettleMilliseconds;
            _timer.Start();
        }

        private void _timer_Elapsed(object sender, ElapsedEventArgs e)
        {
            lock (_sync)
            {
                if (!_started || _timer == null)
                {
                    return;
                }
                var now = Context.TimeProvider.GetUtcNow();
                var inside = IsInside(now, out var next);
                if (_state != inside)
                {
                    _state = inside;
                    Context.Dispatcher.DispatchValue(new LogicOutputChanged(_output, inside).Instance, inside);
                }
                _timer.Stop();
                _timer.Interval = LocalClock.IntervalUntil(Context.TimeProvider, next);
                _timer.Start();
            }
        }

        /// <summary>
        /// Whether <paramref name="now"/> is inside a window, and the next start or end after it (at most an hour ahead)
        /// </summary>
        internal bool IsInside(DateTimeOffset now, out DateTimeOffset next)
        {
            var provider = Context.TimeProvider;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, provider.LocalTimeZone).DateTime);
            var inside = false;
            next = now.AddHours(1);

            // yesterday's window can run over midnight into today
            for (var i = -1; i <= 1; i++)
            {
                var day = today.AddDays(i);
                var start = LocalClock.At(provider, day, _start).AddMinutes(StartOffsetMinutes);
                var end = LocalClock.At(provider, day, _end).AddMinutes(EndOffsetMinutes);
                if (end < start)
                {
                    end = LocalClock.At(provider, day.AddDays(1), _end).AddMinutes(EndOffsetMinutes);
                }

                if (start <= now && now < end)
                {
                    inside = true;
                }
                if (start > now && start < next)
                {
                    next = start;
                }
                if (end > now && end < next)
                {
                    next = end;
                }
            }
            return inside;
        }
    }
}
