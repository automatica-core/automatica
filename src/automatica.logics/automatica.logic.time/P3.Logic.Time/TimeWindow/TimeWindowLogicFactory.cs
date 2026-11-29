using System;
using Automatica.Core.Base.Templates;
using Automatica.Core.EF.Models;
using Automatica.Core.Logic;

namespace P3.Logic.Time.TimeWindow
{
    /// <summary>
    /// Time window: O is 1 between a start and an end time of day (each with an offset), e.g. sunset to 23:00.
    /// Unlike "Pulse at" + RS flip-flop it works from the clock, so after a restart O is right at once.
    /// </summary>
    public class TimeWindowLogicFactory : LogicFactory
    {
        internal const string DefaultStart = "17:00:00";
        internal const string DefaultEnd = "23:00:00";

        public static readonly Guid Output = new Guid("3f0c8d2e-6a41-4b7e-9d15-2c8f4e7a9b61");

        public static readonly Guid ParamStart = new Guid("a6d2f9c4-1b37-4e8a-8f52-7c0e3d9b4a15");
        public static readonly Guid ParamStartOffset = new Guid("5e8b1a73-d4c2-4f96-a0e1-9b3c7d2f8e46");
        public static readonly Guid ParamEnd = new Guid("c9174e2b-8f5a-4d63-b2c8-1e6a0f9d7b34");
        public static readonly Guid ParamEndOffset = new Guid("71b3e5d8-2c9f-4a07-8e4b-d6f1a3c0e927");

        public override string LogicName => "Time.TimeWindow";
        public override Version LogicVersion => new Version(1, 0, 0, 0);
        public override Guid LogicGuid => new Guid("e4a7c2d9-5f18-4b3e-9c6a-8d0f2b7e1a53");

        public override void InitTemplates(ILogicTemplateFactory factory)
        {
            factory.CreateLogicTemplate(LogicGuid, "TIME.TIME_WINDOW.NAME", "TIME.TIME_WINDOW.DESCRIPTION", "time.time_window", "TIME.NAME", 100, 100);

            factory.CreateLogicInterfaceTemplate(Output, "O", "TIME.TIME_WINDOW.OUTPUT.DESCRIPTION", "output", LogicGuid, LogicInterfaceDirection.Output, 0, 1, RuleInterfaceType.Status);

            // all linkable: e.g. the sun driver's Sunset feeds the start
            factory.CreateParameterLogicInterfaceTemplate(ParamStart, "TIME.TIME_WINDOW.START.NAME", "TIME.TIME_WINDOW.START.DESCRIPTION", "start", LogicGuid, 1, RuleInterfaceParameterDataType.Text, DefaultStart, true);
            factory.CreateParameterLogicInterfaceTemplate(ParamStartOffset, "TIME.TIME_WINDOW.START_OFFSET.NAME", "TIME.TIME_WINDOW.START_OFFSET.DESCRIPTION", "start_offset", LogicGuid, 2, RuleInterfaceParameterDataType.Double, 0, true);
            factory.CreateParameterLogicInterfaceTemplate(ParamEnd, "TIME.TIME_WINDOW.END.NAME", "TIME.TIME_WINDOW.END.DESCRIPTION", "end", LogicGuid, 3, RuleInterfaceParameterDataType.Text, DefaultEnd, true);
            factory.CreateParameterLogicInterfaceTemplate(ParamEndOffset, "TIME.TIME_WINDOW.END_OFFSET.NAME", "TIME.TIME_WINDOW.END_OFFSET.DESCRIPTION", "end_offset", LogicGuid, 4, RuleInterfaceParameterDataType.Double, 0, true);
        }

        public override ILogic CreateLogicInstance(ILogicContext context)
        {
            return new TimeWindowRule(context);
        }
    }
}
