using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Netfds.Infrastructure.Data;

public sealed class NetfdsDbContextFactory : IDesignTimeDbContextFactory<NetfdsDbContext>
{
    public NetfdsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NetfdsDbContext>()
            .UseSqlite("Data Source=netfds-design.db")
            .Options;
        return new NetfdsDbContext(options);
    }
}
