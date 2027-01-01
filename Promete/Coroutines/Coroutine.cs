using System;
using System.Collections;
using System.Runtime.ExceptionServices;

namespace Promete.Coroutines;

/// <summary>
/// 実行中のコルーチンを表すクラスです。
/// 自身を<c>yield return</c>することで、このコルーチンが完了するまで待機できます。
/// </summary>
public class Coroutine : YieldInstruction
{
    private readonly IEnumerator _runningAction;
    private bool _isExecuting;
    private bool _needsDisposal;
    private bool _isDisposed;

#pragma warning disable SA1401 // Fields should be private (internal field is intentionally exposed; see code review backlog)
    internal bool IsKeepAlive;
#pragma warning restore SA1401

    internal Coroutine(IEnumerator runningAction, CoroutineStartTiming startTiming)
    {
        _runningAction = runningAction;
        StartTiming = startTiming;
    }

    /// <summary>
    /// コルーチンが実行中かどうかを示す値を取得します。
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <inheritdoc />
    public override bool KeepWaiting => IsRunning;

    /// <summary>
    /// このコルーチンが完了した後に実行されるコールバックを取得します。
    /// </summary>
    public Action? ThenAction { get; private set; }

    /// <summary>
    /// このコルーチンが例外をスローした場合に実行されるコールバックを取得します。
    /// </summary>
    public Action<Exception>? ErrorAction { get; private set; }

    internal object? Current => _runningAction.Current;

    internal CoroutineStartTiming StartTiming { get; }

    internal long StartFrame { get; set; } = -1;

    internal ExceptionDispatchInfo? PendingError { get; set; }

    internal bool CompletedOnStart { get; set; }

    internal Coroutine? FirstStepChild { get; set; }

    internal bool IsStepping { get; set; }

    internal void Start()
    {
        IsRunning = true;
    }

    internal void Stop()
    {
        IsRunning = false;

        if (_isExecuting)
        {
            _needsDisposal = true;
        }
        else
        {
            DisposeRunningAction();
        }
    }

    internal void DisposeRunningAction()
    {
        if (_isDisposed)
            return;
        _isDisposed = true;
        (_runningAction as IDisposable)?.Dispose();
    }

    /// <summary>
    /// コルーチンが完了した後に実行されるコールバックを設定します。
    /// </summary>
    /// <returns></returns>
    public Coroutine Then(Action callback)
    {
        if (CompletedOnStart)
        {
            callback();
            return this;
        }

        ThenAction = callback;
        return this;
    }

    /// <summary>
    /// コルーチンが例外をスローした場合に実行されるコールバックを設定します。
    /// </summary>
    /// <returns></returns>
    public Coroutine Error(Action<Exception> callback)
    {
        ErrorAction = callback;
        return this;
    }

    /// <summary>
    /// シーンが切り替わっても、コルーチンを破棄せず継続するよう設定します。
    /// </summary>
    /// <returns></returns>
    public Coroutine KeepAlive(bool keepAlive = true)
    {
        IsKeepAlive = keepAlive;
        FirstStepChild?.KeepAlive(keepAlive);
        return this;
    }

    internal bool MoveNext()
    {
        _isExecuting = true;
        try
        {
            return _runningAction.MoveNext();
        }
        finally
        {
            _isExecuting = false;
            if (_needsDisposal)
            {
                DisposeRunningAction();
                _needsDisposal = false;
            }
        }
    }
}
