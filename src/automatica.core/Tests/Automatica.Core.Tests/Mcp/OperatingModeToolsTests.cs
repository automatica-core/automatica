using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Automatica.Core.Internals.Cache.Common;
using Automatica.Core.Internals.OperatingModes;
using Automatica.Core.Mcp;
using Automatica.Core.Mcp.Tools;
using Automatica.Core.Model.Models.User;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol;
using Moq;
using Xunit;

namespace Automatica.Core.Tests.Mcp
{
    public class OperatingModeToolsTests
    {
        private OperatingModeConfiguration _configuration = OperatingModeConfiguration.CreateDefault();

        private OperatingModeTools Tools(string role)
        {
            var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "patrik"), new Claim(ClaimTypes.Role, role) }, "Bearer"));
            var access = new McpAccess(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } }, Mock.Of<ISettingsCache>());

            var service = new Mock<IOperatingModeService>();
            service.Setup(a => a.Configuration).Returns(() => _configuration);
            service.Setup(a => a.ModeExists(It.IsAny<string>())).Returns<string>(m => _configuration.Modes.Any(x => string.Equals(x.Key, m, StringComparison.OrdinalIgnoreCase)));
            service.Setup(a => a.ActiveModes).Returns(new List<string>());
            service.Setup(a => a.Days(It.IsAny<DateOnly>(), It.IsAny<int>())).Returns(new List<OperatingModeDay>());
            service.Setup(a => a.SaveAsync(It.IsAny<OperatingModeConfiguration>(), It.IsAny<CancellationToken>()))
                .Returns<OperatingModeConfiguration, CancellationToken>((c, _) => Task.FromResult(_configuration = c));
            return new OperatingModeTools(service.Object, access);
        }

        [Fact]
        public async Task SetOperatingPeriod_AddsThenReplacesThenRemoves_ByName()
        {
            var tools = Tools(Role.AdminRole);

            await tools.SetOperatingPeriod("VACATION", "Urlaub", "2026-12-08", "2026-12-10");
            var result = await tools.SetOperatingPeriod(OperatingModeContract.Vacation, "urlaub", "2026-12-08", "2026-12-11");

            var period = Assert.Single(result.Periods);
            Assert.Equal(OperatingModeContract.Vacation, period.Mode);
            Assert.Equal("2026-12-11", period.End);

            result = await tools.SetOperatingPeriod(OperatingModeContract.Vacation, "Urlaub", remove: true);
            Assert.Empty(result.Periods);
        }

        [Fact]
        public async Task SetOperatingPeriod_RejectsBadInput_AndNonAdmins()
        {
            var tools = Tools(Role.AdminRole);
            await Assert.ThrowsAsync<McpException>(() => tools.SetOperatingPeriod("vacation", "x", "2026-12-10", "2026-12-08"));
            await Assert.ThrowsAsync<McpException>(() => tools.SetOperatingPeriod("nope", "x", "2026-12-08", "2026-12-10"));
            await Assert.ThrowsAsync<McpException>(() => tools.SetOperatingPeriod("vacation", "x", "08.12.2026", "2026-12-10"));
            await Assert.ThrowsAsync<McpException>(() => Tools("Visualization").SetOperatingPeriod("vacation", "x", "2026-12-08", "2026-12-10"));
        }
    }
}
