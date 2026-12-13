public class AbilityStep : CommandStep
{
    private ActorId sourceId;
    private Ability ability;
    private TargetInfo targetInfo;

    public TargetInfo TargetInfo => targetInfo;
    public Ability Ability => ability;

    public AbilityStep(ActorId sourceId, Ability ability, TargetInfo targetInfo)
    {
        this.sourceId = sourceId;
        this.ability = ability;
        this.targetInfo = targetInfo;
    }

    public override void Start(BattleContext ctx)
    {
        base.Start(ctx);

        // LATE VALIDATION : occurs at execution rather than command input
        if (!ValidateRequirements() || !ValidateTarget())
        {
            MutateToWaitStep();
            IsFinished = true;
            return;
        }

        context.Events.Subscribe<AbilityCompletedEvent>(OnAbilityCompleted);
        context.Events.Publish(new AbilityRequestEvent(sourceId, ability, targetInfo));
    }

    private void OnAbilityCompleted(AbilityCompletedEvent e)
    {
        if (e.ActorId != sourceId)
        {
            return;
        }

        context.Events.Unsubscribe<AbilityCompletedEvent>(OnAbilityCompleted);
        IsFinished = true;
    }

    public override void Cancel()
    {
        context.Events.Unsubscribe<AbilityCompletedEvent>(OnAbilityCompleted);
        base.Cancel();
    }

    private bool ValidateRequirements()
    {
       foreach (var req in ability.Requirements)
       {
           if (!req.MeetsRequirement(sourceId, context)) return false;
       }

       return true;
    }

    private bool ValidateTarget()
    {
        if (targetInfo.Mode == TargetingMode.PointAoE) return true;

        // 1. If actor-targeted ability then check that actor is still alive
        if (targetInfo.TargetActor.HasValue)
        {
            if (!context.Actors.TryGetActor(targetInfo.TargetActor.Value, out var targetActor)) return false;

            if (ability.CanTargetDead ? targetActor.IsAlive : !targetActor.IsAlive) return false;
        }

        // 2. Ask RangeSystem if target is currently in range
        return context.Range.IsActorInRange(sourceId, ability, targetInfo);
    }

    private void MutateToWaitStep()
    {
        // Give Actor ATB refund
        context.Events.Publish(new ATBChangeRequestEvent(sourceId, ability.RefundPercent, false));

        // TODO: May need to also publish something like AbilityFizzleEvent or CommandMutateEvent
    }
}