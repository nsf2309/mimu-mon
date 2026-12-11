using MimuMon.Core.Config;
using MimuMon.Service;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = MimuMon.Core.Models.AppInfo.ServiceName;
});
builder.Services.AddHostedService<ApiHostedService>();

var host = builder.Build();
await host.RunAsync();
