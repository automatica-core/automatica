using System.ComponentModel;
using System.Globalization;
using Automatica.Core.Internals.OperatingModes;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Automatica.Core.Mcp.Tools
{
    /// <summary>
    /// Operating modes (public holiday, vacation, school holidays, own modes) and their periods. Same access as the
    /// admin page: JWT callers need the admin role, API key callers writing needs 'mcpAllowWrite'.
    /// </summary>
    [McpServerToolType]
    public class OperatingModeTools
    {
        private readonly IOperatingModeService _service;
        private readonly McpAccess _access;

        public OperatingModeTools(IOperatingModeService service, McpAccess access)
        {
            _service = service;
            _access = access;
        }

        private void EnsureCanSee()
        {
            if (!_access.IsApiKeyCaller && !_access.IsAdmin)
            {
                throw new McpException("Operating modes are available to administrators only");
            }
        }

        [McpServerTool(Name = "get_operating_modes", Title = "Get operating modes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("Lists the operating modes (key, name, manual override), their periods (date ranges, e.g. a vacation) and which modes are active today and on the next days.")]
        public OperatingModesInfo GetOperatingModes(
            [Description("How many days ahead to show, 1 to 60 (default 14).")] int days = 14)
        {
            EnsureCanSee();
            return Info(_service.Configuration, Math.Clamp(days, 1, 60));
        }

        [McpServerTool(Name = "set_operating_period", Title = "Set an operating mode period", Destructive = true, Idempotent = true, OpenWorld = true)]
        [Description("Adds or changes a period of an operating mode, e.g. vacation from 2026-12-08 to 2026-12-10 (both days included). " +
                     "A period with the same name and mode is replaced; remove = true deletes it. Logics and automations that check the mode react at once.")]
        public async Task<OperatingModesInfo> SetOperatingPeriod(
            [Description("Mode key: vacation, public-holiday, school-holidays or the key of an own mode (see get_operating_modes).")] string mode,
            [Description("Name of the period, e.g. \"Urlaub Dezember\".")] string name,
            [Description("First day, yyyy-MM-dd.")] string start = null,
            [Description("Last day (included), yyyy-MM-dd.")] string end = null,
            [Description("true deletes the period with this name and mode.")] bool remove = false,
            CancellationToken token = default)
        {
            EnsureCanSee();
            if (!_access.CanWrite)
            {
                throw new McpException("Writing is disabled for the MCP API key. Enable the setting 'mcpAllowWrite' or log in with a user token.");
            }
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new McpException("A name is required");
            }
            if (!_service.ModeExists(mode))
            {
                throw new McpException($"Unknown operating mode {mode}");
            }

            // work on a copy, the service swaps in the saved configuration
            var configuration = OperatingModeConfiguration.Parse(_service.Configuration.ToJson());
            mode = configuration.Modes.First(m => string.Equals(m.Key, mode, StringComparison.OrdinalIgnoreCase)).Key;
            var existing = configuration.Periods.FirstOrDefault(p => p.Mode == mode && string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

            if (remove)
            {
                if (existing == null)
                {
                    throw new McpException($"No period {name} for {mode}");
                }
                configuration.Periods.Remove(existing);
            }
            else
            {
                var from = ParseDate(start, nameof(start));
                var to = ParseDate(end, nameof(end));
                if (to < from)
                {
                    throw new McpException("end is before start");
                }
                if (existing == null)
                {
                    existing = new OperatingPeriod { Id = Guid.NewGuid().ToString("N"), Mode = mode, Name = name.Trim() };
                    configuration.Periods.Add(existing);
                }
                existing.Start = from;
                existing.End = to;
                existing.Yearly = false;
                existing.Enabled = true;
            }

            var saved = await _service.SaveAsync(configuration, token);
            return Info(saved, 14);
        }

        private static DateOnly ParseDate(string value, string name)
        {
            if (DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                return date;
            }
            throw new McpException($"{name} must be a date yyyy-MM-dd");
        }

        private OperatingModesInfo Info(OperatingModeConfiguration configuration, int days)
        {
            return new OperatingModesInfo(
                configuration.Modes.Select(m => new OperatingModeInfo(m.Key, m.Name, m.Manual)).ToList(),
                configuration.Periods.Select(p => new OperatingPeriodInfo(p.Name, p.Mode, p.Start.ToString("yyyy-MM-dd"), p.End.ToString("yyyy-MM-dd"), p.Yearly, p.Enabled)).ToList(),
                _service.ActiveModes,
                _service.Days(_service.Today, days).Select(d => new OperatingModeDayInfo(d.Date.ToString("yyyy-MM-dd"), d.Modes)).ToList());
        }
    }

    public record OperatingModesInfo(IReadOnlyList<OperatingModeInfo> Modes, IReadOnlyList<OperatingPeriodInfo> Periods, IReadOnlyList<string> ActiveToday, IReadOnlyList<OperatingModeDayInfo> Days);

    public record OperatingModeInfo(string Key, string Name, bool? Manual);

    public record OperatingPeriodInfo(string Name, string Mode, string Start, string End, bool Yearly, bool Enabled);

    public record OperatingModeDayInfo(string Date, IReadOnlyList<string> Modes);
}
