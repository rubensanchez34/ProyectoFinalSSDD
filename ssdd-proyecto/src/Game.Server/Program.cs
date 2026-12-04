using Game.Core;
using Game.Server;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);
/* 
    1. Cargar configuración de rabbitMQ
    2. Crear instancia de RabbitGameEventPublisher con la configuración cargada.
    3. Llamar a InitializeAsync() para inicializar la conexión y el canal de RabbitMQ.
    4. Resgistrar RabbitGameEventPublisher como singleton en el contenedor de servicios, con el evento de publicación creado.
*/
var rabbitOptions = RabbitMqConnectionOptions.FromConfiguration(builder.Configuration);
await using var eventPublisher = new RabbitGameEventPublisher(rabbitOptions);
await eventPublisher.InitializeAsync();
builder.Services.AddSingleton<IGameEventPublisher>(eventPublisher);

var serverAddress = Environment.GetEnvironmentVariable("GAME_SERVER_URL") ?? "http://localhost:5000";

builder.WebHost.UseUrls(serverAddress);

builder.WebHost.ConfigureKestrel(options =>
    options.ConfigureEndpointDefaults(endpoint => endpoint.Protocols = HttpProtocols.Http2));

// añadir servicios gRPC y registrar GameCoordinator y RandomDiceRoller como singleton
builder.Services.AddGrpc();
builder.Services.AddSingleton<IDiceRoller, RandomDiceRoller>(); // Crea un único generador de dados aleatorios para todo el servidor, nos pide la interffaz IDiceRoller y entregamos un RandomDiceRoller
builder.Services.AddSingleton<GameCoordinator>();
//--------


await using var app = builder.Build();
// mapear el servicio gRPC
app.MapGrpcService<GameGrpcService>();
//--------

app.MapGet("/", () => "Servidor de juego gRPC.");
await app.RunAsync();
