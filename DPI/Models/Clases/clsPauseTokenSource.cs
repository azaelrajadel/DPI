using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace DPI.Models.Clases
{
    //public class PauseTokenSource
    //{
    //    private TaskCompletionSource<bool> _pausedTcs = new TaskCompletionSource<bool>();
    //    private bool _paused;

    //    public PauseToken Token => new PauseToken(this);

    //    private readonly object _syncRoot = new object();


    //    public bool IsPaused
    //    {
    //        get
    //        {
    //            lock (_syncRoot)
    //            {
    //                return _paused;
    //            }
    //        }
    //    }

    //    public void Pause()
    //    {
    //        if (!_paused)
    //        {
    //            _pausedTcs = new TaskCompletionSource<bool>();
    //            _paused = true;
    //        }
    //    }

    //    public void Resume()
    //    {
    //        if (_paused)
    //        {
    //            _pausedTcs.SetResult(true);
    //            _paused = false;
    //        }
    //    }

    //    public Task WaitWhilePausedAsync() => _paused ? _pausedTcs.Task : Task.CompletedTask;
    //}

    //public struct PauseToken
    //{
    //    private readonly PauseTokenSource _source;
    //    internal PauseToken(PauseTokenSource source) => _source = source;
    //    public Task WaitWhilePausedAsync(CancellationToken cancellationToken)
    //    {
    //        return _source?.WaitWhilePausedAsync() ?? Task.CompletedTask;
    //    }
    //}

    //public static class PauseTokenExtensions
    //{
    //    public static void WaitWhilePaused(this PauseToken pauseToken, CancellationToken cancellationToken)
    //    {
    //        pauseToken.WaitWhilePausedAsync(cancellationToken).GetAwaiter().GetResult();
    //    }
    //}

    public class PauseTokenSource : IDisposable
    {
        private TaskCompletionSource<bool> _pausedTcs = new TaskCompletionSource<bool>();
        private bool _paused;
        private CancellationTokenSource _linkedCts;
        private readonly object _syncRoot = new object();
        private bool _disposed;

        public PauseToken Token => new PauseToken(this);

        public bool IsPaused
        {
            get
            {
                lock (_syncRoot)
                {
                    return _paused;
                }
            }
        }

        public void Pause()
        {
            lock (_syncRoot)
            {
                if (!_paused)
                {
                    _pausedTcs = new TaskCompletionSource<bool>();
                    _paused = true;
                }
            }
        }

        public void Resume()
        {
            lock (_syncRoot)
            {
                if (_paused)
                {
                    _pausedTcs.TrySetResult(true);
                    _paused = false;
                }
            }
        }

        public void Reset()
        {
            lock (_syncRoot)
            {
                _paused = false;
                _pausedTcs?.TrySetCanceled();
                _linkedCts?.Dispose();
                _linkedCts = null;
            }
        }

        public void Dispose()
        {
            lock (_syncRoot)
            {
                if (_disposed) return;

                _disposed = true;
                _paused = false; // <-- Añadir esta línea
                _linkedCts?.Dispose();
                _pausedTcs?.TrySetCanceled();
            }
        }

        public async Task WaitWhilePausedAsync(CancellationToken cancellationToken)
        {
            Task pauseTask;
            CancellationToken linkedToken;

            lock (_syncRoot)
            {
                if (!_paused) return;
                pauseTask = _pausedTcs.Task;
                _linkedCts?.Dispose();
                _linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                linkedToken = _linkedCts.Token;
            }

            try
            {
                while (true)
                {
                    var delayTask = Task.Delay(Timeout.Infinite, linkedToken);
                    var completedTask = await Task.WhenAny(pauseTask, delayTask);

                    if (completedTask == pauseTask || linkedToken.IsCancellationRequested)
                        break;
                }
            }
            catch (TaskCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            finally
            {
                lock (_syncRoot)
                {
                    if (_linkedCts != null && !_disposed)
                    {
                        _linkedCts.Dispose();
                        _linkedCts = null;
                    }
                }
            }
        }

        
    }

    public struct PauseToken
    {
        private readonly PauseTokenSource _source;
        internal PauseToken(PauseTokenSource source) => _source = source;

        public Task WaitWhilePausedAsync(CancellationToken cancellationToken)
        {
            return _source?.WaitWhilePausedAsync(cancellationToken) ?? Task.CompletedTask;
        }
    }

    public static class PauseTokenExtensions
    {
        public static void WaitWhilePaused(this PauseToken pauseToken, CancellationToken cancellationToken)
        {
            try
            {
                pauseToken.WaitWhilePausedAsync(cancellationToken).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

}