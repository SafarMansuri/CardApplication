using CardApplicationAPI.Data.Entities;
using CardApplicationAPI.Models;
using CardApplicationAPI.Services.Interfaces;

namespace CardApplicationAPI.Services.Implementations
{
    public class SqlExcelFileStorage : IExcelFileStorage
    {
        public Task<StoredExcelFileResult> StoreAsync(string module, string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new StoredExcelFileResult("SqlServer", null, content));
        }

        public Task<byte[]?> ReadAsync(ExcelImportFileEntity entity, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(entity.FileContent);
        }
    }
}
