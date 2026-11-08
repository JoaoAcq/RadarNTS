using NtRadar.Worker.Host;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

WorkerHost.Configure(builder);

await builder.Build().RunAsync();
