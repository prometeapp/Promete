using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;

namespace Promete.Coroutines;

/// <summary>
/// コルーチンの実行を制御するクラスです。
/// </summary>
public class CoroutineManager
{
    private readonly Dictionary<Coroutine, YieldInstruction?> _coroutines = new();
    private readonly PrometeApp _app;

    public CoroutineManager(PrometeApp app)
    {
        _app = app;
        app.Update += Update;
        app.SceneWillChange += _ => ClearAllNonKeepAliveCoroutines();
    }

    /// <summary>
    /// <see cref="Start(IEnumerator)"/> で使われる開始タイミングを取得または設定します。
    /// </summary>
    public CoroutineStartTiming DefaultStartTiming { get; set; }

    /// <summary>
    /// 指定されたコルーチンを開始します。
    /// </summary>
    /// <returns></returns>
    public Coroutine Start(IEnumerator coroutine)
    {
        return Start(coroutine, DefaultStartTiming);
    }

    /// <summary>
    /// 指定されたタイミングでコルーチンを開始します。
    /// </summary>
    /// <returns></returns>
    public Coroutine Start(IEnumerator coroutine, CoroutineStartTiming timing)
    {
        return Start(coroutine, timing, false);
    }

    /// <summary>
    /// 指定されたコルーチンを停止します。
    /// </summary>
    public void Stop(Coroutine coroutine)
    {
        _coroutines.Remove(coroutine);
        if (coroutine.IsRunning || coroutine.PendingError is null)
            coroutine.Stop();
    }

    /// <summary>
    /// 実行中の全てのコルーチンを停止します。
    /// </summary>
    public void Clear()
    {
        // Stop
        _coroutines.Keys.ToList().ForEach(Stop);
    }

    private Coroutine Start(IEnumerator coroutine, CoroutineStartTiming timing, bool isKeepAlive)
    {
        var c = new Coroutine(coroutine, timing).KeepAlive(isKeepAlive);

        _coroutines[c] = null;
        c.Start();
        if (timing == CoroutineStartTiming.Immediate)
        {
            c.StartFrame = _app.FrameIndex;
            Step(c, true);
        }
        return c;
    }

    private void Update()
    {
        foreach (
            var (coroutine, instruction) in _coroutines.Select(c => (c.Key, c.Value)).ToArray()
        )
        {
            // 更新の外で始まった最初のステップの途中に、入れ子の更新が来ることがある
            if (coroutine.IsStepping)
                continue;
            if (coroutine.PendingError is { } pending)
            {
                if (!_coroutines.ContainsKey(coroutine))
                    continue;
                try
                {
                    Stop(coroutine);
                }
                catch (Exception) { }
                coroutine.PendingError = null;
                if (coroutine.ErrorAction == null)
                    pending.Throw();
                coroutine.ErrorAction.Invoke(pending.SourceException);
                continue;
            }
            if (IsStoppedInStep(coroutine))
                continue;
            if (
                coroutine.StartTiming == CoroutineStartTiming.Immediate
                && coroutine.StartFrame == _app.FrameIndex
            )
                continue;
            if (instruction is { KeepWaiting: true })
                continue;
            if (IsStoppedInStep(coroutine))
                continue;
            Step(coroutine, false);
        }
    }

    private void Step(Coroutine coroutine, bool isFirstStep)
    {
        coroutine.IsStepping = true;
        try
        {
            var hasNext = coroutine.MoveNext();
            if (IsStoppedInStep(coroutine))
                return;

            if (hasNext)
            {
                var current = coroutine.Current;
                if (IsStoppedInStep(coroutine))
                    return;

                var instruction = ToYieldInstruction(
                    current,
                    coroutine.StartTiming,
                    coroutine.IsKeepAlive
                );
                if (isFirstStep && current is IEnumerator)
                    coroutine.FirstStepChild = instruction as Coroutine;
                if (IsStoppedInStep(coroutine))
                    return;

                _coroutines[coroutine] = instruction;
                return;
            }

            if (isFirstStep)
            {
                try
                {
                    coroutine.DisposeRunningAction();
                }
                catch (Exception ex)
                {
                    coroutine.PendingError = ExceptionDispatchInfo.Capture(ex);
                    return;
                }
                coroutine.CompletedOnStart = true;
                Stop(coroutine);
                return;
            }

            Stop(coroutine);
            coroutine.ThenAction?.Invoke();
        }
        catch (Exception ex)
        {
            if (isFirstStep)
            {
                coroutine.PendingError = ExceptionDispatchInfo.Capture(ex);
                return;
            }

            Stop(coroutine);
            if (coroutine.ErrorAction == null)
                throw;
            coroutine.ErrorAction.Invoke(ex);
        }
        finally
        {
            coroutine.IsStepping = false;
        }
    }

    private YieldInstruction ToYieldInstruction(
        object? obj,
        CoroutineStartTiming timing,
        bool isKeepAlive
    )
    {
        return obj switch
        {
            YieldInstruction y => y,
            IEnumerator ie => Start(ie, timing, isKeepAlive),
            Task t => new WaitForTask(t),
            ValueTask t => new WaitForTask(t),
            _ => new WaitUntilNextFrame(),
        };
    }

    private static bool IsStoppedInStep(Coroutine coroutine)
    {
        return coroutine.StartTiming == CoroutineStartTiming.Immediate && !coroutine.IsRunning;
    }

    private void ClearAllNonKeepAliveCoroutines()
    {
        var nonKeepAliveCoroutines = _coroutines.Keys.Where(c => !c.IsKeepAlive).ToList();
        nonKeepAliveCoroutines.ForEach(Stop);
    }
}
