using CardApplicationAPI.Data.Entities;
using CardApplicationAPI.Models;

namespace CardApplicationAPI.Services.Interfaces
{
    public interface IExcelFileStorage
    {
        Task<StoredExcelFileResult> StoreAsync(string module, string fileName, byte[] content, CancellationToken cancellationToken = default);
        Task<byte[]?> ReadAsync(ExcelImportFileEntity entity, CancellationToken cancellationToken = default);
    }
}
