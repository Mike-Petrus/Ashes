using System.Collections.Generic;

public class BattleActionQueue
{
    private BattleEventBus events;
    private Queue<BattleCommand> queue = new();
    private readonly Dictionary<ActorId, int> queuedActorCounts = new();

    public BattleActionQueue(BattleEventBus eventBus)
    {
        events = eventBus;
        events.Subscribe<CommandBuiltEvent>(OnCommandBuilt);
    }

    private void OnCommandBuilt(CommandBuiltEvent e)
    {
        Enqueue(e.Command);
    }

    public void Enqueue(BattleCommand command)
    {
        queue.Enqueue(command);
        queuedActorCounts.TryGetValue(command.ActorId, out int count);
        queuedActorCounts[command.ActorId] = count + 1;
    }

    public BattleCommand Dequeue()
    {
        if (queue.Count == 0) return null;

        var command = queue.Dequeue();
        if (queuedActorCounts.TryGetValue(command.ActorId, out int count))
        {
            if (count <= 1) queuedActorCounts.Remove(command.ActorId);
            else queuedActorCounts[command.ActorId] = count - 1;
        }
        return command;
    }

    public bool HasCommands()
    {
        return queue.Count > 0;
    }

    public bool HasQueuedCommand(ActorId actorId)
    {
        return queuedActorCounts.ContainsKey(actorId);
    }
}