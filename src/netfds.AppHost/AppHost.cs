var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("netfds", "../netfds/netfds.csproj");

builder.Build().Run();
