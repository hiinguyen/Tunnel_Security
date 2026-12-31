using LineGateway;

// Cách dựng ba lớp (truyền thông tuyến - GI - phần MQTT) và video nằm ở AddLineGateway để test đầu cuối dùng chung.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSystemd();
builder.Services.AddLineGateway(builder.Configuration);

builder.Build().Run();
