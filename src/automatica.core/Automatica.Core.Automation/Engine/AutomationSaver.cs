using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Automatica.Core.Automation.Definition;
using Automatica.Core.EF.Models;
using Automatica.Core.EF.Models.Automations;
using Microsoft.EntityFrameworkCore;
using AutomationEntity = Automatica.Core.EF.Models.Automations.Automation;

namespace Automatica.Core.Automation.Engine
{
    public sealed class AutomationSaveRequest
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsEnabled { get; set; } = true;
        public string Mode { get; set; }
        public int MaxRuns { get; set; } = 10;
        public Guid? This2AreaInstance { get; set; }
        public Guid? This2CategoryInstance { get; set; }
        /// <summary>The definition as JSON (see README.md)</summary>
        public string Definition { get; set; }
    }

    /// <summary>
    /// The outcome of a save: the stored automation, or why it was not stored (bad input, validation errors, unknown id)
    /// </summary>
    public sealed record AutomationSaveResult(AutomationEntity Automation, IReadOnlyList<ValidationProblem> Problems, string Error, bool NotFound)
    {
        public bool Saved => Automation != null;
    }

    /// <summary>
    /// Creates or updates an automation like the editor does: parse, validate (errors block enabled automations),
    /// store with its references and reload it in the engine. Used by the web API and the MCP server.
    /// </summary>
    public static class AutomationSaver
    {
        public static bool TryParseMode(string mode, out AutomationMode result)
        {
            if (string.IsNullOrEmpty(mode))
            {
                result = AutomationMode.Single;
                return true;
            }
            return Enum.TryParse(mode, true, out result) && Enum.IsDefined(result);
        }

        public static async Task<AutomationSaveResult> SaveAsync(AutomaticaContext db, IAutomationEngine engine, Guid? id, AutomationSaveRequest request, CancellationToken token = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Name))
            {
                return new AutomationSaveResult(null, null, "A name is required", false);
            }
            if (!TryParseMode(request.Mode, out var mode))
            {
                return new AutomationSaveResult(null, null, $"Unknown mode {request.Mode}", false);
            }

            AutomationDefinition definition;
            try
            {
                definition = AutomationJson.Parse(request.Definition);
            }
            catch (AutomationDefinitionException e)
            {
                return new AutomationSaveResult(null, null, e.Message, false);
            }

            var problems = await engine.ValidateAsync(definition, id, token);
            if (request.IsEnabled && problems.Any(a => a.Severity == ValidationSeverity.Error))
            {
                return new AutomationSaveResult(null, problems, "The automation has errors", false);
            }

            var now = DateTime.UtcNow;
            AutomationEntity entity;
            if (id.HasValue)
            {
                entity = await db.Automations.Include(a => a.References).SingleOrDefaultAsync(a => a.ObjId == id.Value, token);
                if (entity == null)
                {
                    return new AutomationSaveResult(null, null, $"Automation {id} not found", true);
                }
                db.AutomationReferences.RemoveRange(entity.References);
                entity.References.Clear();
            }
            else
            {
                entity = new AutomationEntity
                {
                    ObjId = Guid.NewGuid(),
                    CreatedAt = now
                };
                db.Automations.Add(entity);
            }

            entity.Name = request.Name.Trim();
            entity.Description = request.Description;
            entity.IsEnabled = request.IsEnabled;
            entity.Mode = mode;
            entity.MaxRuns = Math.Clamp(request.MaxRuns, 1, 50);
            entity.This2AreaInstance = request.This2AreaInstance;
            entity.This2CategoryInstance = request.This2CategoryInstance;
            entity.Definition = AutomationJson.Serialize(definition);
            entity.ModifiedAt = now;

            // added through the DbSet: found via the navigation, a set (generated) key on a tracked automation means "modified" to EF
            foreach (var (referenceId, type, role) in AutomationReferences.Collect(definition))
            {
                db.AutomationReferences.Add(new AutomationReference
                {
                    ObjId = Guid.NewGuid(),
                    This2Automation = entity.ObjId,
                    ReferenceId = referenceId,
                    ReferenceType = type,
                    Role = role
                });
            }

            await db.SaveChangesAsync(token);
            await engine.ReloadAsync(entity.ObjId, token);
            return new AutomationSaveResult(entity, problems, null, false);
        }
    }
}
