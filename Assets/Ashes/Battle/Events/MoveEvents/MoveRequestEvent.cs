using System.Collections.Generic;

public class MoveRequestEvent : IBattleEvent
{
    public ActorId ActorId;
    public SimVector3 Start;
    public SimVector3 Destination;
    public List<SimVector3> CachedPath;

    public MoveRequestEvent(ActorId actorId, SimVector3 start, SimVector3 destination, List<SimVector3> cachedPath = null)
    {
        ActorId = actorId;
        Start = start;
        Destination = destination;
        CachedPath = cachedPath;
    }
}