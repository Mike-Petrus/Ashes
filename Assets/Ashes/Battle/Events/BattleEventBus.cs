using System;
using System.Collections.Generic;

public class BattleEventBus
{
    public const int DefaultMaxCascadePasses = 32;

    // Maps an Event Type -> List of listeners
    private Dictionary<Type, List<Action<IBattleEvent>>> listeners = new();
    private Dictionary<Delegate, Action<IBattleEvent>> callbackLookup = new();

    private Queue<IBattleEvent> currentQueue = new();
    private Queue<IBattleEvent> nextQueue = new();

    // Deffered modification tracking
    private bool isProcessing = false;
    private List<PendingModifier> pendingModifiers = new();

    public int MaxCascadePasses { get; set; }
    public event Action<string> OnOverflowDetected;

    private struct PendingModifier
    {
        public Type EventType;
        public Action<IBattleEvent> Wrapper;
        public Delegate OriginalCallback;
        public bool IsAdd;
    }

    public BattleEventBus(int maxCascadePasses = DefaultMaxCascadePasses)
    {
        MaxCascadePasses = maxCascadePasses;
    }

    // Registers a listener for an Event Type
    // Generic <T> = Event Type e.g. BattleTickEvent
    public void Subscribe<T>(Action<T> callback) where T : IBattleEvent // why?
    {
        if (callback == null) return;

        var type = typeof(T);

        // Convert a typed callback into an Action<IBattleEvent>
        // e.g. callback = void OnTick(BattleTickEvent tick)
        // but dictionary expects Action<IBattleEvent>, so wrap it: e => callback((T)e)
        Action<IBattleEvent> wrapper = (e) => callback((T)e);

        if (isProcessing)
        {
            pendingModifiers.Add(new PendingModifier { EventType = type, Wrapper = wrapper, OriginalCallback = callback, IsAdd = true });
            return;
        }

        ApplySubscribe(type, wrapper, callback);
    }

    public void Unsubscribe<T>(Action<T> callback) where T : IBattleEvent
    {
        if (callback == null) return;

        var type = typeof(T);
        
        if (isProcessing)
        {
            // Defer even if callback was added earlier int he same wave
            callbackLookup.TryGetValue(callback, out var existingWrapper);
            pendingModifiers.Add(new PendingModifier { EventType = type, Wrapper = existingWrapper, OriginalCallback = callback, IsAdd = false });
            return;
        }

        if (callbackLookup.TryGetValue(callback, out var wrapper))
        {
                ApplyUnsubscribe(type, wrapper, callback);
        }
    }

    // Publishing sends an event e.g. eventBus.Publish(new BattleTickEvent(deltaTime));
    public void Publish<T>(T eventData) where T : IBattleEvent
    {
        if (eventData == null) return;
        nextQueue.Enqueue(eventData);
    }

    public void ProcessEvents()
    {
        int passCount = 0;
        // Swap queues each pass
        // Loop continuously until both queues are drained
        // Ensures cascading events resolve in the same frame

        while (currentQueue.Count > 0 || nextQueue.Count > 0)
        {
            if (++passCount > MaxCascadePasses)
            {
                int droppedCount = currentQueue.Count + nextQueue.Count;
                currentQueue.Clear();
                nextQueue.Clear();
                isProcessing = false;
                ProcessPendingModifiers();

                OnOverflowDetected?.Invoke(
                    $"[BattleEventBus] Cascade exceeded {MaxCascadePasses} passes. " +
                    $"Aborted {droppedCount} queued event(s) to prevent an infinite loop.");
                return;
            }

            var temp = currentQueue;
            currentQueue = nextQueue;
            nextQueue = temp;

            isProcessing = true;
            
            try
            {
                while (currentQueue.Count > 0)
                {
                    var eventData = currentQueue.Dequeue();
                    var type = eventData.GetType();

                    if (listeners.TryGetValue(type, out var eventListeners))
                    {
                        // No snapshot. Just iterate the existing list
                        foreach (var listener in eventListeners)
                        {
                            listener(eventData);
                        }
                    }
                }
            }
            finally
            {
                // Aways restore state and apply deferred modifers BETWEEN waves
                isProcessing = false;
                ProcessPendingModifiers();
            }
        }
    }

    private void ProcessPendingModifiers()
    {
        if (pendingModifiers.Count == 0) return;

        foreach (var mod in pendingModifiers)
        {
            if (mod.IsAdd)
            {
                ApplySubscribe(mod.EventType, mod.Wrapper, mod.OriginalCallback);
            }
            else
            {
                var wrapperToRemove = mod.Wrapper;
                if (wrapperToRemove == null)
                {
                    callbackLookup.TryGetValue(mod.OriginalCallback, out wrapperToRemove);
                }

                if (wrapperToRemove != null)
                {
                    ApplyUnsubscribe(mod.EventType, wrapperToRemove, mod.OriginalCallback);
                }
            }
        }
        pendingModifiers.Clear();
    }

    private void ApplySubscribe(Type type, Action<IBattleEvent> wrapper, Delegate original)
    {
        // Guard against double-subscribing the same delegate and leaking the first wrapper
        if (callbackLookup.ContainsKey(original)) return;
        
        if (!listeners.ContainsKey(type))
        {
            listeners[type] = new List<Action<IBattleEvent>>();
        }

        callbackLookup[original] = wrapper;
        listeners[type].Add(wrapper);
    }

    private void ApplyUnsubscribe(Type type, Action<IBattleEvent> wrapper, Delegate original)
    {
        if (listeners.TryGetValue(type, out var list))
        {
            list.Remove(wrapper);
        }

        callbackLookup.Remove(original);
    }
}
