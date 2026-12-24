using System;
using System.Collections.Generic;
using System.Text;
using TMS.Application.DTOs.ReportDTOs;
using TMS.Application.DTOs.TyreDTOs;
using TMS.Domain.Entities;

namespace TMS.Application.Interfaces.Repositories
{
    public interface ITyreRepository
    {
        #region Query Methods
        Task<Tyre?> FindByIdAsync(int id);
        Task<Tyre?> FindByCodeAsync(string code);
        Task<(List<Tyre> Items, int TotalCount)> GetPagedAsync(
            TyreFilterDTO filter,
            int? operatorScope = null,
            bool activeOnly = false);
        #endregion

        #region Reporting Methods
        Task<List<ProductionByDayDTO>> GetProductionByDayAsync();
        Task<List<ProductionByShiftDTO>> GetProductionByShiftAsync();
        Task<List<ProductionByMachineDTO>> GetProductionByMachineAsync();
        Task<List<ProductionByOperatorDTO>> GetProductionByOperatorAsync();
        Task<Dictionary<string, int>> GetProducedByCodeAsync(DateTime asOfDate);
        #endregion

        #region Command Methods
        /// <summary>
        /// Runs the action in a transaction that holds a lock on the tyre row, so two requests cannot
        /// check and change the stock of the same tyre at once. The tyre is null when it does not exist.
        /// </summary>
        Task<T> WithLockedTyreAsync<T>(int id, Func<Tyre?, Task<T>> action);

        Task AddAsync(Tyre tyre);
        Task SaveChangesAsync();
        #endregion
    }
}
