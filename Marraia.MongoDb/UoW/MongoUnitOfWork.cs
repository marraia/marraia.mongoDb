using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Marraia.MongoDb.Diagnostics;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.UoW.Interfaces;
using MongoDB.Driver;

namespace Marraia.MongoDb.UoW
{
    /// <inheritdoc cref="IMongoUnitOfWork"/>
    public sealed class MongoUnitOfWork : IMongoUnitOfWork
    {
        private const string TransientTransactionErrorLabel = "TransientTransactionError";
        private const string UnknownTransactionCommitResultLabel = "UnknownTransactionCommitResult";

        private static readonly Random Jitter = new Random();

        private readonly IMongoContext _context;
        private IClientSessionHandle? _session;
        private Activity? _activity;
        private bool _ownsActivity;
        private long _startTimestamp;
        private bool _disposed;

        public MongoUnitOfWork(IMongoContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public IClientSessionHandle? Session => _session != null && _session.IsInTransaction ? _session : null;

        public bool HasActiveTransaction => Session != null;

        public IMongoUnitOfWork BeginTransaction(TransactionOptions? options = null)
        {
            EnsureCanBegin();
            var session = _context.Client.StartSession();
            Start(session, options, activity: null);
            return this;
        }

        public async Task<IMongoUnitOfWork> BeginTransactionAsync(TransactionOptions? options = null,
                                                                  CancellationToken cancellationToken = default)
        {
            EnsureCanBegin();
            var session = await _context.Client
                                        .StartSessionAsync(options: null, cancellationToken)
                                        .ConfigureAwait(false);
            Start(session, options, activity: null);
            return this;
        }

        public bool Commit()
        {
            var session = Session;
            if (session is null)
                return false;

            try
            {
                session.CommitTransaction();
                End("commit");
            }
            catch (Exception ex)
            {
                End("error", ex);
                throw;
            }

            return true;
        }

        public async Task<bool> CommitAsync(CancellationToken cancellationToken = default)
        {
            var session = Session;
            if (session is null)
                return false;

            try
            {
                await session.CommitTransactionAsync(cancellationToken).ConfigureAwait(false);
                End("commit");
            }
            catch (Exception ex)
            {
                End("error", ex);
                throw;
            }

            return true;
        }

        public bool Rollback()
        {
            var session = Session;
            if (session is null)
                return false;

            try
            {
                session.AbortTransaction();
            }
            finally
            {
                End("rollback");
            }

            return true;
        }

        public async Task<bool> RollbackAsync(CancellationToken cancellationToken = default)
        {
            var session = Session;
            if (session is null)
                return false;

            try
            {
                await session.AbortTransactionAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                End("rollback");
            }

            return true;
        }

        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation,
                                                    TransactionRetryOptions? options = null,
                                                    CancellationToken cancellationToken = default)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            await ExecuteInTransactionAsync<bool>(async ct =>
            {
                await operation(ct).ConfigureAwait(false);
                return true;
            }, options, cancellationToken).ConfigureAwait(false);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation,
                                                          TransactionRetryOptions? options = null,
                                                          CancellationToken cancellationToken = default)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            options ??= new TransactionRetryOptions();
            if (options.MaxRetries < 0)
                throw new ArgumentOutOfRangeException(nameof(options), "MaxRetries não pode ser negativo.");

            for (var attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureCanBegin();

                // Span da tentativa: é o "atual", então as operações dos repositórios ficam como filhas dele.
                var activity = MarraiaMongoDbTelemetry.StartTransactionActivity(makeCurrent: true, attempt);
                try
                {
                    var session = await _context.Client
                                                .StartSessionAsync(options: null, cancellationToken)
                                                .ConfigureAwait(false);
                    Start(session, options.TransactionOptions, activity);

                    var result = await operation(cancellationToken).ConfigureAwait(false);
                    await CommitWithRetryAsync(options.MaxRetries, cancellationToken).ConfigureAwait(false);
                    return result;
                }
                catch (Exception ex) when (attempt <= options.MaxRetries
                                           && HasLabel(ex, TransientTransactionErrorLabel)
                                           && !cancellationToken.IsCancellationRequested)
                {
                    await AbortQuietlyAsync("retry", ex).ConfigureAwait(false);
                    MarraiaMongoDbTelemetry.RecordRetry(activity, ex, attempt);
                    await Task.Delay(GetDelay(options.BaseDelay, attempt), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    await AbortQuietlyAsync("rollback", ex).ConfigureAwait(false);
                    throw;
                }
                finally
                {
                    activity?.Dispose();
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            if (_session is null)
                return;

            try
            {
                // Transação não confirmada: desfaz (o mesmo que o servidor faria ao expirar a sessão).
                if (_session.IsInTransaction)
                    _session.AbortTransaction();
            }
            catch
            {
                // Melhor esforço: a sessão é encerrada logo abaixo e o servidor descarta a transação.
            }
            finally
            {
                End("rollback");
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
                return;

            _disposed = true;
            await AbortQuietlyAsync("rollback", exception: null).ConfigureAwait(false);
        }

        private async Task CommitWithRetryAsync(int maxRetries, CancellationToken cancellationToken)
        {
            for (var commitAttempt = 0; ; commitAttempt++)
            {
                try
                {
                    await _session!.CommitTransactionAsync(cancellationToken).ConfigureAwait(false);
                    End("commit");
                    return;
                }
                catch (Exception ex) when (commitAttempt < maxRetries && HasLabel(ex, UnknownTransactionCommitResultLabel))
                {
                    // Resultado desconhecido (ex.: rede caiu durante o commit): o commit pode ser repetido com segurança.
                }
            }
        }

        private void EnsureCanBegin()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(MongoUnitOfWork));
            if (_session != null)
                throw new InvalidOperationException("Já existe uma transação ativa nesta MongoUnitOfWork. Faça Commit ou Rollback antes de iniciar outra.");
        }

        private void Start(IClientSessionHandle session, TransactionOptions? options, Activity? activity)
        {
            try
            {
                session.StartTransaction(options);
            }
            catch
            {
                session.Dispose();
                throw;
            }

            _session = session;
            _startTimestamp = Stopwatch.GetTimestamp();
            _ownsActivity = activity is null;
            _activity = activity ?? MarraiaMongoDbTelemetry.StartTransactionActivity(makeCurrent: false);
        }

        private async Task AbortQuietlyAsync(string outcome, Exception? exception)
        {
            if (_session is null)
                return;

            try
            {
                if (_session.IsInTransaction)
                    await _session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // Melhor esforço: a sessão é encerrada logo abaixo e o servidor descarta a transação.
            }
            finally
            {
                End(outcome, exception);
            }
        }

        private void End(string outcome, Exception? exception = null)
        {
            if (_session is null)
                return;

            MarraiaMongoDbTelemetry.RecordTransaction(_startTimestamp, outcome);

            if (_activity != null)
            {
                _activity.SetTag(MarraiaMongoDbTelemetry.OutcomeTag, outcome);
                if (exception != null)
                {
                    _activity.SetStatus(ActivityStatusCode.Error, exception.Message);
                    _activity.SetTag(MarraiaMongoDbTelemetry.ErrorTypeTag, MarraiaMongoDbTelemetry.GetErrorType(exception));
                }

                if (_ownsActivity)
                    _activity.Dispose();
            }

            _activity = null;
            _ownsActivity = false;

            _session.Dispose();
            _session = null;
        }

        private static bool HasLabel(Exception exception, string label)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is MongoException mongoException && mongoException.HasErrorLabel(label))
                    return true;
            }

            return false;
        }

        private static TimeSpan GetDelay(TimeSpan baseDelay, int attempt)
        {
            if (baseDelay <= TimeSpan.Zero)
                return TimeSpan.Zero;

            double jitter;
            lock (Jitter)
                jitter = Jitter.NextDouble();

            // Exponencial (1x, 2x, 4x...) limitado a 32x, mais até 1x de variação aleatória.
            var factor = Math.Pow(2, Math.Min(attempt - 1, 5)) + jitter;
            return TimeSpan.FromMilliseconds(baseDelay.TotalMilliseconds * factor);
        }
    }
}
