using System;
using P3.Logic.Time.Tests.TestSupport;
using P3.Logic.Time.TimeWindow;
using Xunit;
using F = P3.Logic.Time.TimeWindow.TimeWindowLogicFactory;

namespace P3.Logic.Time.Tests.TimeWindow
{
    /// <summary>
    /// Time window in Europe/Vienna
    /// </summary>
    public class TimeWindowTests : TimeLogicTest<TimeWindowLogicFactory>
    {
        public TimeWindowTests() : base(TimeZones.Vienna)
        {
        }

        private static DateTime V(int year, int month, int day, int hour, int minute = 0, int second = 0) => TimeZones.ViennaToUtc(year, month, day, hour, minute, second);

        private void Configure(object start, object end, double startOffset = 0, double endOffset = 0)
        {
            Interface(F.ParamStart).Value = start;
            Interface(F.ParamStartOffset).Value = startOffset;
            Interface(F.ParamEnd).Value = end;
            Interface(F.ParamEndOffset).Value = endOffset;
            Start();
        }

        [Fact]
        public void AfterARestartInsideTheWindow_SwitchesOnAtOnce()
        {
            // power cut: the core is back at 16:50, sunset was 16:13
            SetUtcNow(V(2026, 11, 29, 16, 50));
            Configure("2026-11-29T16:13:31.2570505", "23:00");
            Assert.Equal(TimeWindowRule.SettleMilliseconds, SutTimer.Interval);
            Assert.Empty(Values(F.Output));

            FireTick();
            Assert.Equal(new object[] { true }, Values(F.Output));
            // next check at the end, 23:00 is more than an hour away
            Assert.Equal(3_600_000, SutTimer.Interval);

            SetUtcNow(V(2026, 11, 29, 23));
            FireTick();
            Assert.Equal(new object[] { true, false }, Values(F.Output));
        }

        [Fact]
        public void OutsideTheWindow_SendsOffOnceAndWakesAtTheStart()
        {
            SetUtcNow(V(2026, 11, 29, 15, 30));
            Configure("16:13", "23:00");
            FireTick();
            Assert.Equal(new object[] { false }, Values(F.Output));
            Assert.Equal(43 * 60_000, SutTimer.Interval);

            // an hourly re-check without a change sends nothing
            SetUtcNow(V(2026, 11, 29, 15, 50));
            FireTick();
            Assert.Equal(new object[] { false }, Values(F.Output));

            SetUtcNow(V(2026, 11, 29, 16, 13));
            FireTick();
            Assert.Equal(new object[] { false, true }, Values(F.Output));
        }

        [Fact]
        public void SunriseWithOffsets_IsTheMorningWindow()
        {
            const string sunrise = "2026-11-29T07:29:28";
            SetUtcNow(V(2026, 11, 29, 6, 40));
            Configure(sunrise, sunrise, -60, 30);
            FireTick();
            Assert.Equal(new object[] { true }, Values(F.Output));

            SetUtcNow(V(2026, 11, 29, 7, 59, 28));
            FireTick();
            Assert.Equal(new object[] { true, false }, Values(F.Output));
        }

        [Fact]
        public void EndBeforeStart_RunsOverMidnight()
        {
            SetUtcNow(V(2026, 11, 30, 2));
            Configure("22:00", "06:00");
            FireTick();
            Assert.Equal(new object[] { true }, Values(F.Output));

            SetUtcNow(V(2026, 11, 30, 6));
            FireTick();
            Assert.Equal(new object[] { true, false }, Values(F.Output));
        }

        [Fact]
        public void StartEqualsEnd_IsAnEmptyWindow()
        {
            SetUtcNow(V(2026, 11, 29, 12));
            Configure("12:00", "12:00");
            FireTick();
            Assert.Equal(new object[] { false }, Values(F.Output));
        }

        [Fact]
        public void ALinkedTimeChange_ReevaluatesAfterTheSettleDelay()
        {
            SetUtcNow(V(2026, 11, 29, 16, 50));
            Configure("17:00", "23:00");
            FireTick();
            Assert.Equal(new object[] { false }, Values(F.Output));

            // the sun driver comes up later than the logic and sends today's sunset
            Sut.ValueChanged(Interface(F.ParamStart), null, new DateTime(2026, 11, 29, 16, 13, 31));
            Assert.Equal(TimeWindowRule.SettleMilliseconds, SutTimer.Interval);
            FireTick();
            Assert.Equal(new object[] { false, true }, Values(F.Output));
        }

        [Fact]
        public void InvalidTime_KeepsThePreviousOne()
        {
            SetUtcNow(V(2026, 11, 29, 18));
            Configure("16:00", "23:00");
            Sut.ValueChanged(Interface(F.ParamEnd), null, "later");
            FireTick();
            Assert.Equal(new object[] { true }, Values(F.Output));
        }

        [Fact]
        public void Restart_SendsTheStateAgain()
        {
            SetUtcNow(V(2026, 11, 29, 18));
            Configure("16:00", "23:00");
            FireTick();
            Stop();
            Start();
            FireTick();
            Assert.Equal(new object[] { true, true }, Values(F.Output));
        }
    }
}
