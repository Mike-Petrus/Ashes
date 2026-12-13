public class PartySelectionState : IInputState
{
    private int currentIndex = 0;

    public void Enter(PlayerTurnController context)
    {
        // Default to the first actor, or whoever we selected previously
        currentIndex = context.PartyActorIds.IndexOf(context.ActiveActorId ?? context.PartyActorIds[0]);
        
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        context.Simulation.Events.Publish(new PartyMemberHoveredEvent(context.PartyActorIds[currentIndex]));
        context.UpdateGhostPreview(false);
    }

    public void ProcessInput(PlayerTurnController context, InputButton button)
    {
        int listSize = context.PartyActorIds.Count;

        if (listSize == 0)
        {
            return;
        }

        switch (button)
        {
            case InputButton.Up:
                currentIndex--;
                
                if (currentIndex < 0 )
                {
                    currentIndex = listSize - 1;
                }

                context.Simulation.Events.Publish(new PartyMemberHoveredEvent(context.PartyActorIds[currentIndex]));
                break;

            case InputButton.Down:
                currentIndex++;

                if (currentIndex >= listSize)
                {
                    currentIndex = 0;
                }
                
                context.Simulation.Events.Publish(new PartyMemberHoveredEvent(context.PartyActorIds[currentIndex]));
                break;

            case InputButton.Confirm:
                ActorId chosenId = context.PartyActorIds[currentIndex];
                
                if (!context.Simulation.CanAcceptCommand(chosenId))
                {
                    context.Simulation.Events.Publish(new PlayerFeedbackEvent("Actor is not ready!"));
                    return;
                }

                context.ActiveActorId = chosenId;
                context.Builder.BeginCommand(context.ActiveActorId.Value);
                context.ChangeState(new RootMenuPhase1State());
                break;

            case InputButton.Cancel:
                context.Simulation.Events.Publish(new PartyMemberHoveredEvent(new ActorId(-1)));
                context.ChangeState(new IdleState(), false);
                break;

            case InputButton.Pursuit:
                context.TogglePursuit(); // Safe to toggle
                break;   
        }
    }

    public void ProcessAnalogLeft(PlayerTurnController context, float x, float y, float deltaTime) { }
    
    public void Exit(PlayerTurnController context) { /* close UI */ }
}