using Game.Contracts;
using Game.Core;
using Grpc.Core;
using CoreGameStatus = Game.Core.GameStatus;
using ProtoGameStatus = Game.Contracts.GameStatus;

namespace Game.Server;

public sealed class GameGrpcService : GameService.GameServiceBase
{
    private readonly GameCoordinator _coordinator;

    public GameGrpcService(GameCoordinator coordinator)
    {
        // a completar asignación de _coordinator
        _coordinator = coordinator;
    }

    public override async Task<GameReply> CreateGame(
        CreateGameRequest request, // request es el mensaje de solicitud gRPC que contiene los datos de la partida a la que se quiere unir
        ServerCallContext context)
    {
        try
        {
            // llamar CreateGameAsync(request.Name, request.PlayerCount, context.CancellationToken)
            var result = await _coordinator.CreateGameAsync(request.Name, request.PlayerCount, context.CancellationToken);

            // convertir State con ToContract y devolver State + PlayerId
            return new GameReply {State = ToContract(result.State), PlayerId = result.PlayerId.ToString("D")}; // Crea el mensaje de respuesta, traduce el estado interno de la partida y convierte el guid del jugador a string
        }  
        catch (GameRuleException exception)
        {
            throw ToRpcException(exception);
        }
    }

    public override async Task<GameReply> JoinGame(
        JoinGameRequest request,
        ServerCallContext context)
    {
        try
        {
            // llamar JoinGameAsync
                 var result = await _coordinator.JoinGameAsync(request.Name, context.CancellationToken); // Llama a JoinGameAsync pasandole el nombre de la partida por parámetro para unirse
            //--------

            return new GameReply
            {
                State = ToContract(result.State),
                PlayerId = result.PlayerId.ToString("D"),

                EventDeliveryWarning = result.EventDeliveryWarning ?? string.Empty // Si no hay advertencia de entrega de eventos, devuelve una cadena vacía, es una propiedad opcional en GameReply
            };
        }
        catch (GameRuleException exception)
        {
            // Lnazar rpcException con ToRpcException
                 throw ToRpcException(exception);
            //--------
        }
    }

    public override Task<GameReply> GetState(GetStateRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.GameId, out var gameId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "El identificador de partida no es válido."));
        }

        try
        {
            return Task.FromResult(new GameReply
            {
                State = ToContract(_coordinator.GetState(gameId)) // En vez de devolver result.State, llama directamente al coordinador para obtener el estado
            });
        }
        catch (GameRuleException exception)
        {
            throw ToRpcException(exception);
        }
    }

    public override async Task<GameReply> Roll(RollRequest request, ServerCallContext context)
    {
        /*
        1. Convierte el identificador de partida de la solicitud a GUID. Si no es válido, devuelve un error gRPC InvalidArgument con el mensaje «El identificador de partida no es válido.».
        2. Convierte el identificador de jugador de la solicitud a GUID. Si no es válido, devuelve un error gRPC InvalidArgument con el mensaje «El identificador de jugador no es válido.».
        3. Solicita al coordinador que realice la tirada de forma asíncrona, pasando ambos identificadores y el token de cancelación de la llamada.
        4. Construye la respuesta con el estado convertido al contrato, el identificador del jugador en formato GUID D y los valores de ambos dados. Incluye la advertencia de entrega de eventos; si no existe, usa una cadena vacía.
        5. Si el coordinador lanza una excepción de reglas del juego, conviértela en una excepción gRPC mediante ToRpcException y propágala.
        */
        if (!Guid.TryParse(request.GameId, out var gameId)) // Paso a Guid el id de la partida y si tiene formato válido lo almacena en gameId, si no es válido lanza una excepción gRPC con el mensaje de error
    {
        throw new RpcException(new Status(StatusCode.InvalidArgument, "El identificador de partida no es válido."));
    }

    if (!Guid.TryParse(request.PlayerId, out var playerId)) // Comprueba que el id del jugador sea válido
    {
        throw new RpcException(new Status(StatusCode.InvalidArgument, "El identificador de jugador no es válido."));
    }

    try
    {
        var result = await _coordinator.RollAsync(gameId, playerId, context.CancellationToken); // Llama a RollAsync del coordinador para lanzar los dados pasandole el id de la partida y el id del jugador

        return new GameReply
        {
            State = ToContract(result.State),
            PlayerId = playerId.ToString("D"),
            FirstDie = result.FirstDie, // Primer dado del jugador
            SecondDie = result.SecondDie, // Segundo dado del jugador
            EventDeliveryWarning = result.EventDeliveryWarning ?? string.Empty
        };
    }
    catch (GameRuleException exception)
    {
        throw ToRpcException(exception);
    }
    }

    private static Game.Contracts.GameState ToContract(GameSnapshot state) // Convierte el estado de la partida (GameSnapshot) al formato GameState de gRPC para poder enviarlo en la respuesta
    {
        var result = new Game.Contracts.GameState
        {
            GameId = state.Id.ToString("D"),
            Name = state.Name,
            Capacity = state.Capacity,
            Status = state.Status switch
            {
                CoreGameStatus.WaitingForPlayers => ProtoGameStatus.WaitingForPlayers,
                CoreGameStatus.InProgress => ProtoGameStatus.InProgress,
                CoreGameStatus.Finished => ProtoGameStatus.Finished,
                _ => throw new InvalidOperationException($"Estado de partida no soportado: {state.Status}.")
            },
            CurrentPlayerId = state.CurrentPlayerId?.ToString("D") ?? string.Empty,
            WinnerId = state.WinnerId?.ToString("D") ?? string.Empty
        };

        result.Players.AddRange(state.Players.Select(player => new Game.Contracts.Player
        {
            PlayerId = player.Id.ToString("D"),
            Number = player.Number,
            Score = player.Score
        }));

        return result;
    }

    private static RpcException ToRpcException(GameRuleException exception) // Convierte las excepciones de lógica del juego (GameRuleException) en excepciones gRPC con su código de estado correspondiente
    {
        var status = exception.Error switch
        {
            GameError.InvalidName or GameError.InvalidPlayerCount => StatusCode.InvalidArgument,
            GameError.GameNotFound => StatusCode.NotFound,
            GameError.GameAlreadyActive => StatusCode.AlreadyExists,
            GameError.GameFull or
                GameError.GameNotStarted or
                GameError.GameFinished or
                GameError.NotPlayersTurn => StatusCode.FailedPrecondition,
            _ => throw new InvalidOperationException($"Error de juego no soportado: {exception.Error}.")
        };

        return new RpcException(new Status(status, exception.Message));
    }
}
