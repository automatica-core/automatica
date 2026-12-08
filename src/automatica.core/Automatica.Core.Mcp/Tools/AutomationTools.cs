using System.ComponentModel;
using Automatica.Core.EF.Models;
using Microsoft.Extensions.Configuration;
using Automatica.Core.Automation.Engine;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Automatica.Core.Mcp.Tools
{
    /// <summary>
    /// Automations (if this then that rules). Like the web UI they are for administrators only: JWT callers need the
    /// admin role, API key callers are configured by an administrator.
    /// </summary>
    [McpServerToolType]
    public class AutomationTools
    {
        private readonly IAutomationStore _store;
        private readonly IAutomationEngine _engine;
        private readonly McpAccess _access;
        private readonly IConfiguration _configuration;

        public AutomationTools(IAutomationStore store, IAutomationEngine engine, McpAccess access, IConfiguration configuration)
        {
            _store = store;
            _engine = engine;
            _access = access;
            _configuration = configuration;
        }

        private void EnsureCanSee()
        {
            if (!_access.IsApiKeyCaller && !_access.IsAdmin)
            {
                throw new McpException("Automations are available to administrators only");
            }
        }

        private void EnsureCanChange()
        {
            EnsureCanSee();
            if (!_access.CanWrite)
            {
                throw new McpException("Writing is disabled for the MCP API key. Enable the setting 'mcpAllowWrite' or log in with a user token.");
            }
        }

        [McpServerTool(Name = "list_automations", Title = "List automations", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("Lists the automations (if this then that rules: triggers, conditions, actions) with their state and last run.")]
        public async Task<IList<AutomationSummary>> ListAutomations(
            [Description("Only automations whose name or description contains this text (case insensitive).")] string query = null,
            CancellationToken token = default)
        {
            EnsureCanSee();
            var automations = await _store.LoadAllAsync(token);
            return automations
                .Where(a => string.IsNullOrWhiteSpace(query) || $"{a.Name} {a.Description}".Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.Name)
                .Select(a => new AutomationSummary(a.ObjId, a.Name, a.Description, a.IsEnabled, a.Mode.ToString(),
                    _engine.GetActiveRunCount(a.ObjId), a.LastRunAt, a.LastRunState?.ToString(), a.LastError))
                .ToList();
        }

        [McpServerTool(Name = "get_automation_runs", Title = "Get automation runs", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("Returns the latest runs of an automation with every step (trigger, conditions with their values, actions), newest first. Use it to explain why an automation did or did not act.")]
        public async Task<IReadOnlyList<AutomationRunInfo>> GetRuns(
            [Description("Automation id from list_automations.")] Guid id,
            [Description("How many runs, 1 to 50.")] int take = 5,
            CancellationToken token = default)
        {
            EnsureCanSee();
            await LoadOrThrowAsync(id, token);
            return await _engine.GetRunsAsync(id, Math.Clamp(take, 1, 50), token);
        }

        [McpServerTool(Name = "run_automation", Title = "Run an automation", Destructive = true, Idempotent = false, OpenWorld = true)]
        [Description("Starts an automation now, as if a trigger fired. Its actions act on the real installation: confirm with the user first.")]
        public async Task<RunAutomationResult> RunAutomation(
            [Description("Automation id from list_automations.")] Guid id,
            [Description("Run the actions even when the conditions are not met.")] bool skipConditions = false,
            CancellationToken token = default)
        {
            EnsureCanChange();
            await LoadOrThrowAsync(id, token);

            var runId = await _engine.RunAsync(id, skipConditions, token);
            return runId switch
            {
                null => new RunAutomationResult(false, null, "Not started: the automation is already running (mode single) or at its run limit."),
                { } queued when queued == Guid.Empty => new RunAutomationResult(true, null, "Queued behind the running run."),
                { } started => new RunAutomationResult(true, started, "Started. Use get_automation_runs for the result.")
            };
        }

        [McpServerTool(Name = "set_automation_enabled", Title = "Switch an automation on or off", Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description("Switches an automation on (its triggers fire) or off. Switching off stops its running runs.")]
        public async Task<AutomationSummary> SetEnabled(
            [Description("Automation id from list_automations.")] Guid id,
            [Description("true switches on, false switches off.")] bool enabled,
            CancellationToken token = default)
        {
            EnsureCanChange();
            await LoadOrThrowAsync(id, token);
            await _engine.SetEnabledAsync(id, enabled, token);

            var automation = await LoadOrThrowAsync(id, token);
            return new AutomationSummary(automation.ObjId, automation.Name, automation.Description, automation.IsEnabled, automation.Mode.ToString(),
                _engine.GetActiveRunCount(id), automation.LastRunAt, automation.LastRunState?.ToString(), automation.LastError);
        }

        [McpServerTool(Name = "get_automation", Title = "Get an automation", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description("Returns an automation with its full definition (triggers, conditions, actions as JSON) and its validation problems. Read it before changing it with save_automation.")]
        public async Task<AutomationDetails> GetAutomation(
            [Description("Automation id from list_automations.")] Guid id,
            CancellationToken token = default)
        {
            EnsureCanSee();
            var automation = await LoadOrThrowAsync(id, token);
            IReadOnlyList<ValidationProblem> problems;
            try
            {
                problems = await _engine.ValidateAsync(Automation.Definition.AutomationJson.Parse(automation.Definition), id, token);
            }
            catch (Automation.Definition.AutomationDefinitionException e)
            {
                problems = new[] { new ValidationProblem("", "invalidDefinition", ValidationSeverity.Error, e.Message) };
            }
            return ToDetails(automation, problems);
        }

        [McpServerTool(Name = "save_automation", Title = "Create or change an automation", Destructive = true, Idempotent = false, OpenWorld = true)]
        [Description("Creates an automation (no id) or replaces one (id from list_automations) like the automation editor. " +
                     "The definition is JSON as in Automatica.Core.Automation/README.md: {\"schema\":1,\"triggers\":[...],\"conditions\":{\"type\":\"group\",\"operator\":\"all\",\"conditions\":[...]},\"actions\":[...]}. " +
                     "Triggers e.g. {\"type\":\"time\",\"id\":\"t1\",\"at\":\"17:00\",\"days\":[]} or {\"type\":\"sun\",\"id\":\"t2\",\"event\":\"sunset\",\"offsetMinutes\":0}; " +
                     "conditions e.g. {\"type\":\"operatingMode\",\"mode\":\"vacation\"} or {\"type\":\"time\",\"after\":\"16:00\",\"before\":\"23:00\"}; " +
                     "actions e.g. {\"type\":\"setValue\",\"node\":\"<data point id>\",\"value\":true} and {\"type\":\"delay\",\"seconds\":60,\"randomToSeconds\":600}. " +
                     "Read an existing one with get_automation for the exact shape. An enabled automation with validation errors is refused (the problems are returned). " +
                     "Its actions act on the real installation once a trigger fires: confirm with the user first.")]
        public async Task<AutomationDetails> SaveAutomation(
            [Description("Name shown in the list.")] string name,
            [Description("The definition as JSON (triggers, conditions, actions).")] string definition,
            [Description("Id of the automation to replace; empty creates a new one.")] Guid? id = null,
            [Description("Optional description.")] string description = null,
            [Description("false stores it switched off (errors are then allowed).")] bool enabled = true,
            [Description("What happens when it fires while running: single (default), restart, queued or parallel.")] string mode = null,
            CancellationToken token = default)
        {
            EnsureCanChange();
            await using var db = new AutomaticaContext(_configuration);
            var result = await AutomationSaver.SaveAsync(db, _engine, id, new AutomationSaveRequest
            {
                Name = name,
                Description = description,
                IsEnabled = enabled,
                Mode = mode,
                Definition = definition
            }, token);

            if (!result.Saved)
            {
                var problems = result.Problems == null ? "" : ": " + string.Join("; ", result.Problems.Select(p => $"{p.Path} {p.Code} {p.Detail}".Trim()));
                throw new McpException(result.Error + problems);
            }
            return ToDetails(result.Automation, result.Problems);
        }

        private AutomationDetails ToDetails(EF.Models.Automations.Automation automation, IReadOnlyList<ValidationProblem> problems)
        {
            return new AutomationDetails(automation.ObjId, automation.Name, automation.Description, automation.IsEnabled, automation.Mode.ToString(),
                automation.Definition, problems ?? Array.Empty<ValidationProblem>(), _engine.GetActiveRunCount(automation.ObjId), automation.LastRunAt,
                automation.LastRunState?.ToString(), automation.LastError);
        }

        private async Task<EF.Models.Automations.Automation> LoadOrThrowAsync(Guid id, CancellationToken token)
        {
            return await _store.LoadAsync(id, token) ?? throw new McpException($"Automation {id} not found");
        }
    }

    public record AutomationSummary(Guid Id, string Name, string Description, bool IsEnabled, string Mode, int ActiveRuns,
        DateTime? LastRunAt, string LastRunState, string LastError);

    public record AutomationDetails(Guid Id, string Name, string Description, bool IsEnabled, string Mode, string Definition,
        IReadOnlyList<ValidationProblem> Problems, int ActiveRuns, DateTime? LastRunAt, string LastRunState, string LastError);

    public record RunAutomationResult(bool Accepted, Guid? RunId, string Message);
}
