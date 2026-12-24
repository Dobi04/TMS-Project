using TMS.Application.DTOs.TyreDTOs;
using TMS.Application.Interfaces.Repositories;
using TMS.Application.Services;
using TMS.Domain.Entities;

namespace TMS.UnitTests;

public class TyreServiceTests
{
    private readonly ITyreRepository _tyres = Substitute.For<ITyreRepository>();
    private readonly IMachineRepository _machines = Substitute.For<IMachineRepository>();
    private readonly TyreService _service;

    public TyreServiceTests()
    {
        _machines.FindByMachineNumberAsync(10).Returns(new Machine { MachineNumber = 10 });
        _service = new TyreService(_tyres, _machines);
    }

    [Fact]
    public async Task CreateTyre_AssignsTheLoggedInOperator()
    {
        var result = await _service.CreateTyreAsync(3, Tyre(machineNumber: 10));

        Assert.Equal(3, result.OperatorId);
        await _tyres.Received(1).SaveChangesAsync();
    }

    [Fact]
    public async Task CreateTyre_OnUnknownMachine_IsRejected()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.CreateTyreAsync(3, Tyre(machineNumber: 99)));
    }

    [Fact]
    public async Task CreateTyre_WithExistingCode_IsRejected()
    {
        _tyres.FindByCodeAsync("T-1").Returns(new Tyre { Code = "T-1" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateTyreAsync(3, Tyre(machineNumber: 10)));
    }

    [Fact]
    public async Task DeleteTyre_DeactivatesInsteadOfRemoving()
    {
        var tyre = new Tyre { Id = 1 };
        _tyres.FindByIdAsync(1).Returns(tyre);

        await _service.DeleteTyreAsync(1);

        Assert.False(tyre.IsActive);
        await _tyres.Received(1).SaveChangesAsync();
    }

    private static CreateTyreDTO Tyre(int machineNumber) => new()
    {
        Code = "T-1", QuantityProduced = 10, MachineNumber = machineNumber
    };
}
