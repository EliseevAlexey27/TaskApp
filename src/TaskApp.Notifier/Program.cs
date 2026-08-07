using TaskApp.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddNotifierInfrastructure(builder.Configuration);
await builder.Build().RunAsync();
