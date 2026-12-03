var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddSingleton<Andhrimnir.Server.Realtime.OrderUpdates>();

var app = builder.Build();

app.MapGet("/", () => "Hello World!");

app.MapHub<Andhrimnir.Server.Realtime.OrderUpdatesHub>("/hubs/order-updates",
    options => options.CloseOnAuthenticationExpiration = true);
app.Run();
