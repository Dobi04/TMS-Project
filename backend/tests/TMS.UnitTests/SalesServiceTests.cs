using TMS.Application.DTOs.SalesDTOs;
using TMS.Application.Interfaces.Repositories;
using TMS.Application.Services;
using TMS.Domain.Entities;

namespace TMS.UnitTests;

public class SalesServiceTests
{
    private readonly ISalesRepository _sales = Substitute.For<ISalesRepository>();
    private readonly ITyreRepository _tyres = Substitute.For<ITyreRepository>();
    private readonly SalesService _service;

    public SalesServiceTests()
    {
        _tyres.FindByCodeAsync("T-1").Returns(new Tyre { Id = 1, Code = "T-1", QuantityProduced = 100 });
        _sales.GetTotalSoldForTyreAsync(1).Returns(70);
        _service = new SalesService(_sales, _tyres);
    }

    [Fact]
    public async Task CreateSale_ForExactlyTheRemainingStock_IsSaved()
    {
        var result = await _service.CreateSaleAsync(5, Sale("T-1", 30));

        Assert.Equal(30, result.QuantitySold);
        Assert.Equal(5, result.RegisteredById);
        await _sales.Received(1).SaveChangesAsync();
    }

    [Fact]
    public async Task CreateSale_AboveRemainingStock_IsRejected()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateSaleAsync(5, Sale("T-1", 31)));

        await _sales.DidNotReceive().SaveChangesAsync();
    }

    [Fact]
    public async Task CreateSale_IgnoresSpacesAroundTyreCode()
    {
        var result = await _service.CreateSaleAsync(5, Sale("  T-1 ", 1));

        Assert.Equal("T-1", result.TyreCode);
    }

    [Fact]
    public async Task CreateSale_ForDeactivatedTyre_IsRejected()
    {
        _tyres.FindByCodeAsync("OLD").Returns(new Tyre { Id = 2, Code = "OLD", QuantityProduced = 100, IsActive = false });

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.CreateSaleAsync(5, Sale("OLD", 1)));
    }

    private static CreateSaleDTO Sale(string code, int quantity) => new()
    {
        TyreCode = code, QuantitySold = quantity, UnitOfMeasure = "pcs", SalePriceByUnit = 50,
        DestinationMarket = "Serbia", PurchasingCompany = "Test d.o.o."
    };
}
