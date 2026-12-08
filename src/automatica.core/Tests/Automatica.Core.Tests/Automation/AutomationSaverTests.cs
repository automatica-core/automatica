using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Automatica.Core.Automation.Definition;
using Automatica.Core.Automation.Engine;
using Automatica.Core.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Automatica.Core.Tests.Automation
{
    public sealed class AutomationSaverTests : IDisposable
    {
        private readonly SqliteTestDatabase _database = new();
        private readonly Mock<IAutomationEngine> _engine = new();

        public AutomationSaverTests()
        {
            using var context = _database.CreateContext();
            context.Database.Migrate();
            _engine.Setup(a => a.ValidateAsync(It.IsAny<AutomationDefinition>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ValidationProblem>());
        }

        private static AutomationSaveRequest Request(string name, params Guid[] nodes) => new()
        {
            Name = name,
            Definition = "{\"schema\":1,\"triggers\":[{\"type\":\"time\",\"id\":\"t1\",\"at\":\"17:00\",\"days\":[]}],\"actions\":[" +
                         string.Join(",", nodes.Select(n => "{\"type\":\"setValue\",\"node\":\"" + n + "\",\"value\":true}")) + "]}"
        };

        [Fact]
        public async Task Save_ThenUpdate_ReplacesTheReferences()
        {
            var light = Guid.NewGuid();
            Guid id;
            await using (var db = _database.CreateContext())
            {
                var created = await AutomationSaver.SaveAsync(db, _engine.Object, null, Request("Abend", light));
                Assert.True(created.Saved);
                id = created.Automation.ObjId;
            }

            var other = Guid.NewGuid();
            await using (var db = _database.CreateContext())
            {
                // same node again plus a new one: used to fail with a concurrency exception (references taken as modified)
                var updated = await AutomationSaver.SaveAsync(db, _engine.Object, id, Request("Abend neu", light, other));
                Assert.True(updated.Saved);
            }

            await using var check = _database.CreateContext();
            var automation = await check.Automations.Include(a => a.References).SingleAsync(a => a.ObjId == id);
            Assert.Equal("Abend neu", automation.Name);
            Assert.Equal(new[] { light, other }.OrderBy(a => a), automation.References.Select(a => a.ReferenceId).Distinct().OrderBy(a => a));
        }

        public void Dispose() => _database.Dispose();
    }
}
