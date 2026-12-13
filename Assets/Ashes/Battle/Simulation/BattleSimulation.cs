public class BattleSimulation
{
    public BattleArena Arena { get; private set;}

    public BattleEventBus Events { get; }
    public IPathfinder Pathfinder { get; }
    
    public ActorRegistry Actors { get; }
    public ActorStateSystem ActorStates { get; }

    public BattleClock Clock { get; }
    public ATBSystem ATB { get; }

    public BattleActionQueue ActionQueue { get; }

    public MovementSystem MovementSystem { get; }
    public PositionSystem PositionSystem { get; }

    public RangeSystem RangeSystem { get; }
    public TargetingSystem TargetingSystem { get; }

    public AbilitySystem AbilitySystem { get; }
    public StatusEffectSystem StatusEffectSystem { get; }
    public EffectPipeline EffectPipeline { get; }

    public BattleContext BattleContext { get; }
    public BattleCommandExecutor CommandExecutor { get; }
    public BattleObserverSystem BattleObserver { get; }

    public EnemyTurnController EnemyAI { get; }

    private bool isBattleOver = false;

    public BattleSimulation(BattleEventBus eventBus, SharedInventory inventory, IPathfinder pathfinder, ILineOfSightChecker lineOfSightChecker, IItemDatabase itemDatabase, IAbilityDatabase abilityDatabase, IStatusEffectDatabase statusDatabase)
    {
        Events = eventBus;
        Pathfinder = pathfinder;

        Actors = new ActorRegistry(Events);
        ActorStates = new ActorStateSystem(Events, Actors);

        Clock = new BattleClock(Events);
        ATB = new ATBSystem(Events, Actors, Clock);

        ActionQueue = new BattleActionQueue(Events);

        MovementSystem = new MovementSystem(Events, ActorStates, Actors);
        PositionSystem = new PositionSystem(Actors, Events);

        RangeSystem = new RangeSystem(Actors, lineOfSightChecker);
        TargetingSystem = new TargetingSystem(Actors, PositionSystem, lineOfSightChecker);

        AbilitySystem = new AbilitySystem(Events, Actors, ActorStates, inventory, TargetingSystem);
        StatusEffectSystem = new StatusEffectSystem(Events, Actors, Clock);
        EffectPipeline = new EffectPipeline(Events, Actors, statusDatabase, PositionSystem);

        BattleContext = new BattleContext
        {
            Events = Events,
            Actors = Actors,
            ActorStates = ActorStates,
            Movement = MovementSystem,
            Position = PositionSystem,
            Path = Pathfinder,
            Abilities = AbilitySystem,
            Inventory = inventory,
            Range = RangeSystem,
            Effects = EffectPipeline,
            Clock = Clock,
            ItemDatabase = itemDatabase,
            AbilityDatabase = abilityDatabase,
            StatusDatabase = statusDatabase
        };

        CommandExecutor = new BattleCommandExecutor(BattleContext);
        BattleObserver = new BattleObserverSystem(BattleContext);

        var enemyCommandBuilder = new BattleCommandBuilder();
        IAIProcessor basicAI = new BasicAIProcessor();
        EnemyAI = new EnemyTurnController(this, enemyCommandBuilder, basicAI);

        Events.Subscribe<BattleEndedEvent>(OnBattleEnded);
    }

    public void Update(float deltaTime)
    {
        if (isBattleOver)
        {
            // Allow Commands and animations to finish for final attack
            // but do not tick the clock or status effects
            CommandExecutor.Update(deltaTime);
            Events.ProcessEvents();
            return;
        }

        // Phase 1: TIME & CONTINUIOUS SIMULATION
        // These only process if Clock.IsRunning = true inside their own Update methods
        Clock.Update(deltaTime);
        StatusEffectSystem.Update(deltaTime);   // Effect ticks and expiration
        ATB.Update(deltaTime);            // ATB bars fill up

        // Phase 2: PHYSICAL WORLD
        // Actors physicall move
        MovementSystem.Update(deltaTime);
        PositionSystem.Update(deltaTime);

        // Phase 3: COMMAND MANAGEMENT
        // The actieve step updates (e.g. AbilityStep animating)
        CommandExecutor.Update(deltaTime);

        // Phase 4: EVENT RESOLUTION
        // Flush the event queue - Any damage, deaths, or UI request that happened
        // in Phases 1-3 are processed
        Events.ProcessEvents();

        // AI PROCESSING
        // Process AI queues now that ActorReadyEvents have been flushed
        EnemyAI.Update(deltaTime);

        // Phase 5: QUEUE & STATE MANAGEMENT
        // check if we need to start another command in the queue or unpause the clock
        TryStartNextCommand();
        TryResumeClock();
    }

    // Called after actors are registered by boostrapper
    // TODO: Implement a PartySystem and EnemySpawner to register actors
    public void InitializeBattle(BattleArena arena)
    {
        Arena = arena;
    }

    private void TryStartNextCommand()
    {
        if (CommandExecutor.IsExecuting)
        {
            return;
        }

        // TODO: Reactions, interrupts
        // ex.
        // if (ReactionSystem.HasReaction())
        // {
        //      StartReactionCommand();
        //      return;
        // }

        while (ActionQueue.HasCommands())
        {
            var command = ActionQueue.Dequeue();

            if (!Actors.TryGetActor(command.ActorId, out var actor) || !actor.IsAlive)
            {
                PositionSystem.ClearReservation(command.ActorId);
                continue;
            }

            Clock.Pause();
            CommandExecutor.StartCommand(command);
            return;
        }
    }

    private void TryResumeClock()
    {
        if (isBattleOver)
        {
            return;
        }

        if (CommandExecutor.IsExecuting)
        {
            return;
        }

        if(Clock.IsRunning)
        {
            return;
        }

        Clock.Resume();
    }

    public bool CanAcceptCommand(ActorId actorId)
    {
        if (!Actors.TryGetActor(actorId, out var actor)) return false;
        if (!actor.IsAlive || !actor.IsReady) return false;
        if (actor.State == ActorState.Stunned) return false;
        if (ActionQueue.HasQueuedCommand(actorId)) return false;
        if (CommandExecutor.CurrentActorId == actorId) return false;
    
        return true;
    }

    private void OnBattleEnded(BattleEndedEvent e)
    {
        isBattleOver = true;

        // TODO: check win/loss and trigger loot collection,
        // battle end sequence, transition to proper game state/game mode
    }
}