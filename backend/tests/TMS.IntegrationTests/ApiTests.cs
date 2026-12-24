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

        var response = await (await api.CreateClientAsAsync(role)).GetAsync(url);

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
        var (code, operatorName) = await ProduceAsync(api, 100);

        var supervisor = await api.CreateClientAsAsync(Roles.QualitySupervisor);
        Assert.Equal(HttpStatusCode.Created, (await SellAsync(supervisor, code, 60)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SellAsync(supervisor, code, 41)).StatusCode);

        var row = (await GetStockAsync(api, code))!.Value;
        Assert.Equal(40, row.GetProperty("stockBalance").GetInt32());

        await api.WithDbAsync(async db =>
        {
            var tyreId = (await db.Tyres.SingleAsync(tyre => tyre.Code == code)).Id.ToString();
            var log = await db.AuditLogs.SingleAsync(entry => entry.EntityName == "Tyre" && entry.EntityId == tyreId);
            Assert.Equal(AuditAction.Create, log.Action);
            Assert.Equal(operatorName, log.Username);
        });
    }

    [Fact]
    public async Task ParallelSales_CannotExceedTheStock()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var (code, _) = await ProduceAsync(api, 100);
        var supervisor = await api.CreateClientAsAsync(Roles.QualitySupervisor);

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => SellAsync(supervisor, code, 30)));

        Assert.Equal(3, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(9, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal(10, (await GetStockAsync(api, code))!.Value.GetProperty("stockBalance").GetInt32());
    }

    [Fact]
    public async Task ProducedQuantity_CannotBeLoweredBelowTheSoldQuantity()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var (code, _) = await ProduceAsync(api, 100);
        var supervisor = await api.CreateClientAsAsync(Roles.QualitySupervisor);
        await SellAsync(supervisor, code, 60);
        var tyre = await FindTyreAsync(api, code);

        Assert.Equal(HttpStatusCode.BadRequest, (await UpdateAsync(59)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(60)).StatusCode);
        Assert.Equal(60, (await FindTyreAsync(api, code)).QuantityProduced);

        Task<HttpResponseMessage> UpdateAsync(int quantityProduced) => supervisor.PutAsJsonAsync($"/api/tyre/{tyre.Id}", new
        {
            code, quantityProduced, operatorId = tyre.OperatorId, productionDate = tyre.ProductionDate,
            productionShift = (int)tyre.ProductionShift, machineNumber = tyre.MachineNumber, isActive = true
        });
    }

    [Fact]
    public async Task DeactivatedTyreWithSales_IsNotInTheStockReport()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var (code, _) = await ProduceAsync(api, 100);
        var supervisor = await api.CreateClientAsAsync(Roles.QualitySupervisor);
        await SellAsync(supervisor, code, 60);

        var deleted = await supervisor.DeleteAsync($"/api/tyre/{(await FindTyreAsync(api, code)).Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Null(await GetStockAsync(api, code));
        Assert.Equal(HttpStatusCode.NotFound, (await SellAsync(supervisor, code, 1)).StatusCode);
    }

    private static async Task<(string Code, string OperatorName)> ProduceAsync(TmsApi api, int quantityProduced)
    {
        var code = "T-" + Guid.NewGuid().ToString("N")[..8];
        var machineNumber = Random.Shared.Next(1, int.MaxValue);
        await api.WithDbAsync(async db =>
        {
            db.Machines.Add(new Machine { MachineNumber = machineNumber, Name = "Press" });
            await db.SaveChangesAsync();
        });

        var (client, user) = await api.CreateUserAsync(Roles.ProductionOperator);
        var produced = await client.PostAsJsonAsync("/api/tyre", new
        {
            code, quantityProduced, productionShift = (int)Shift.Morning, machineNumber
        });
        Assert.Equal(HttpStatusCode.Created, produced.StatusCode);
        return (code, user.Username);
    }

    private static async Task<Tyre> FindTyreAsync(TmsApi api, string code)
    {
        Tyre? tyre = null;
        await api.WithDbAsync(async db => tyre = await db.Tyres.SingleAsync(item => item.Code == code));
        return tyre!;
    }

    private static async Task<JsonElement?> GetStockAsync(TmsApi api, string code)
    {
        var report = await (await api.CreateClientAsAsync(Roles.BusinessUnitLeader))
            .GetFromJsonAsync<JsonElement>("/api/reports/stock-balance");
        var rows = report.EnumerateArray().Where(item => item.GetProperty("tyreCode").GetString() == code).ToList();
        return rows.Count == 0 ? null : rows.Single();
    }

    private static Task<HttpResponseMessage> SellAsync(HttpClient client, string tyreCode, int quantitySold) =>
        client.PostAsJsonAsync("/api/sales", new
        {
            tyreCode, quantitySold, unitOfMeasure = "pcs", salePriceByUnit = 50,
            destinationMarket = "Serbia", purchasingCompany = "Test d.o.o."
        });
}
