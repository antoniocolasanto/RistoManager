using Microsoft.EntityFrameworkCore;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// EF Core context for the local RistoManager store.
/// Business entities are added with the phases that define their requirements.
/// </summary>
public sealed class RistoManagerDbContext(DbContextOptions<RistoManagerDbContext> options) : DbContext(options)
{
}
