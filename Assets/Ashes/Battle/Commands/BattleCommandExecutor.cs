using System.Collections.Generic;

public class BattleCommandExecutor : IBattleSystem
{
    private BattleContext context;

    private BattleCommand currentCommand;
    private int currentStepIndex;
    private CommandStep currentStep;

    public ActorId? CurrentActorId => currentCommand?.ActorId;

    public BattleCommandExecutor(BattleContext ctx)
    {
        context = ctx;
    }

    public bool IsExecuting => currentCommand != null;

    // TODO: Later systems (camera, animatio, UI) will need these events to react to
    // CommandStartedEvent, CommandFinishedEvent, CommandStepStartedEvent

    public void StartCommand(BattleCommand command)
    {
        if (currentCommand != null)
        {
            throw new System.Exception("Command already executing.");
        }

        if (command == null || command.Steps.Count == 0)
        {
            throw new System.Exception("Command has no steps.");
        }

        currentCommand = command;

        if (currentCommand.IsPursuit)
        {
            EvaluatePursuitCommand(command);
        }

        currentStepIndex = 0;
        context.Events.Publish(new CommandStartedEvent(command));

        StartCurrentStep();
    }

    private void StartCurrentStep()
    {
        if (currentStepIndex >= currentCommand.Steps.Count)
        {
            FinishCommand();
            return;
        }

        // Abort remaining steps if the caster died mid-command (e.g. HPCost self-KO)
        if (!context.Actors.TryGetActor(currentCommand.ActorId, out var actor) || !actor.IsAlive)
        {
            FinishCommand();
            return;
        }

        currentStep = currentCommand.Steps[currentStepIndex];

        if (currentStep == null)
        {
            throw new System.Exception($"Command step {currentStepIndex} is null.");
        }

        context.Events.Publish(new CommandStepStartedEvent(currentStep));
        currentStep.Start(context);

        // Handle steps that finish immediately
        if (currentStep.IsFinished)
        {
            AdvanceStep();
        }
    }

    public void Update(float deltaTime)
    {
        if (currentCommand == null)
        {
            return;
        }

        currentStep?.Update(deltaTime);     


        if (currentStep != null && currentStep.IsFinished)
        {
            AdvanceStep();
        }
    }

    private void AdvanceStep()
    {
        currentStepIndex++;
        StartCurrentStep();
    }

    private void FinishCommand()
    {
        context.Events.Publish(new CommandFinishedEvent(currentCommand));
        
        currentCommand = null;
        currentStep = null;
    }

    private void EvaluatePursuitCommand(BattleCommand command)
    {
        if (!context.Actors.TryGetActor(command.ActorId, out var sourceActor) || !sourceActor.IsAlive) return;

        // 1. Extract steps to determine intent
        AbilityStep ogAbility = null;

        foreach (CommandStep step in command.Steps)
        {
            if (step is AbilityStep abilityStep)
            {
                ogAbility = abilityStep;
                break;
            }
        }

        if (ogAbility == null) return;

        // Release stale reservation from queue time before computing fresh destination
        context.Position.ClearReservation(command.ActorId);

        var ability = ogAbility.Ability;
        var targetInfo = ogAbility.TargetInfo;
        bool isFollow = ability is DummyAbility dummy && dummy.AbilityId == "system_follow";

        SimVector3 newDest = sourceActor.Position;
        List<SimVector3> newPath = new List<SimVector3>();
        var rebuiltSteps = new List<CommandStep>();
        
        // ---- package regular move + wait ; return;
        if (targetInfo.TargetActor.HasValue)
        {
            if (!context.Actors.TryGetActor(targetInfo.TargetActor.Value, out var targetActor) || (!targetActor.IsAlive && !ability.CanTargetDead))
            {
                // Target died before our turn: skip movement and let AbilityStep fizzle & refund ATB
                rebuiltSteps.Add(ogAbility);
                command.OverwriteSteps(rebuiltSteps);
                return;
            }

            // Only recalculate a move if we aren't already in range
            if (isFollow || !context.Range.IsInRange(sourceActor.Position, sourceActor.Radius, ability, targetInfo))
            {
                if (TacticalPathfindingUtility.TryCalculateMoveDestination(
                    sourceActor, targetActor, ability, context, out var validDest, out var validPath))
                {
                    newDest = validDest;
                    newPath = validPath;
                }
                else
                {
                    var testPoints = TacticalPathfindingUtility.GetTestPoints(sourceActor, targetActor);
                    var fallbackGoal = testPoints.Count > 0 ? testPoints[0] : targetActor.Position;
                    newDest = TacticalPathfindingUtility.CalculatePartialMove(sourceActor, fallbackGoal, context, out newPath);
                }
            }
        }
        else if (!context.Range.IsInRange(sourceActor.Position, sourceActor.Radius, ability, targetInfo))
        {
            newDest = TacticalPathfindingUtility.CalculatePartialMove(sourceActor, targetInfo.TargetPosition, context, out newPath);
        }

        if (newPath != null && newPath.Count >= 2 && SimVector3.Distance(sourceActor.Position, newDest) > 0.1f)
        {
            context.Position.ReserveSpace(command.ActorId, newDest);
            rebuiltSteps.Add(new MoveStep(command.ActorId, newDest, newPath));
        }

        rebuiltSteps.Add(ogAbility);
        command.OverwriteSteps(rebuiltSteps);
    }
}