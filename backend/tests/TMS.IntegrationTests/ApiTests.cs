using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TMS.Domain.Entities;
using TMS.Domain.Enums;

namespace TMS.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class ApiTests(DatabaseFixture database)
{
    [Theory]
    [InlineData(Roles.Guest, "/api/tyre", HttpStatusCode.Forbidden)]
    [InlineData(Roles.ProductionOperator, "/api/tyre/mine", HttpStatusCode.OK)]
    [InlineData(Roles.ProductionOperator, "/api/auditlog", HttpStatusCode.Forbidden)]
    [InlineData(Roles.QualitySupervisor, "/api/auditlog", HttpStatusCode.OK)]
    [InlineData(Roles.QualitySupervisor, "/api/reports/stock-balance", HttpStatusCode.Forbidden)]
    [InlineData(Roles.BusinessUnitLeader, "/api/reports/stock-balance", HttpStatusCode.OK)]
    public async Task Endpoint_AllowsOnlyTheRightRoles(Roles role, string url, HttpStatusCode expected)
    {
        await using var api = new TmsApi(database.ConnectionString);

        var response = await api.CreateClientAs(role).GetAsync(url);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Endpoint_WithoutLogin_IsUnauthorized()
    {
        await using var api = new TmsApi(database.ConnectionString);

        var response = await api.CreateHttpsClient().GetAsync("/api/tyre");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProductionAndSale_AreReflectedInStockReportAndAuditLog()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var code = "T-" + Guid.NewGuid().ToString("N")[..8];
        var machineNumber = Random.Shared.Next(1, int.MaxValue);
        await api.WithDbAsync(async db =>
        {
            db.Machines.Add(new Machine { MachineNumber = machineNumber, Name = "Press" });
            await db.SaveChangesAsync();
        });

        var produced = await api.CreateClientAs(Roles.ProductionOperator).PostAsJsonAsync("/api/tyre", new
        {
            code, quantityProduced = 100, productionShift = (int)Shift.Morning, machineNumber
        });
        Assert.Equal(HttpStatusCode.Created, produced.StatusCode);

        var supervisor = api.CreateClientAs(Roles.QualitySupervisor);
        Assert.Equal(HttpStatusCode.Created, (await SellAsync(supervisor, code, 60)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SellAsync(supervisor, code, 41)).StatusCode);

        var report = await api.CreateClientAs(Roles.BusinessUnitLeader)
            .GetFromJsonAsync<JsonElement>("/api/reports/stock-balance");
        var row = report.EnumerateArray().Single(item => item.GetProperty("tyreCode").GetString() == code);
        Assert.Equal(40, row.GetProperty("stockBalance").GetInt32());

        await api.WithDbAsync(async db =>
        {
            var tyreId = (await db.Tyres.SingleAsync(tyre => tyre.Code == code)).Id.ToString();
            var log = await db.AuditLogs.SingleAsync(entry => entry.EntityName == "Tyre" && entry.EntityId == tyreId);
            Assert.Equal(AuditAction.Create, log.Action);
            Assert.Equal("test", log.Username);
        });
    }

    private static Task<HttpResponseMessage> SellAsync(HttpClient client, string tyreCode, int quantitySold) =>
        client.PostAsJsonAsync("/api/sales", new
        {
            tyreCode, quantitySold, unitOfMeasure = "pcs", salePriceByUnit = 50,
            destinationMarket = "Serbia", purchasingCompany = "Test d.o.o."
        });
}
