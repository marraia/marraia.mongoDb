using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace Marraia.MongoDb.Diagnostics
{
    /// <summary>
    /// Nomes para registrar a telemetria da biblioteca no OpenTelemetry:
    /// <c>.AddSource(MarraiaMongoDbTelemetry.ActivitySourceName)</c> e <c>.AddMeter(MarraiaMongoDbTelemetry.MeterName)</c>.
    /// Sem um listener registrado, a instrumentação não grava nada e o custo é desprezível.
    /// </summary>
    public static class MarraiaMongoDbTelemetry
    {
        /// <summary>Nome do <see cref="System.Diagnostics.ActivitySource"/> (traces).</summary>
        public const string ActivitySourceName = "Marraia.MongoDb";

        /// <summary>Nome do <see cref="System.Diagnostics.Metrics.Meter"/> (métricas).</summary>
        public const string MeterName = "Marraia.MongoDb";

        private static readonly string? Version = typeof(MarraiaMongoDbTelemetry).Assembly.GetName().Version?.ToString();

        internal static readonly ActivitySource Source = new ActivitySource(ActivitySourceName, Version);
        internal static readonly Meter Meter = new Meter(MeterName, Version);

        /// <summary>Duração de cada operação de repositório.</summary>
        internal static readonly Histogram<double> OperationDuration = Meter.CreateHistogram<double>(
            "marraia.mongodb.operation.duration", "s",
            "Duração de cada operação de repositório (RepositoryBase e MeasureAsync da RepositoryStandard).");

        /// <summary>Duração das transações da UnitOfWork, do início ao Commit/Rollback.</summary>
        internal static readonly Histogram<double> TransactionDuration = Meter.CreateHistogram<double>(
            "marraia.mongodb.transaction.duration", "s",
            "Duração das transações da MongoUnitOfWork, do início ao Commit/Rollback.");

        /// <summary>Novas tentativas de transação feitas pelo ExecuteInTransactionAsync.</summary>
        internal static readonly Counter<long> TransactionRetries = Meter.CreateCounter<long>(
            "marraia.mongodb.transaction.retries", "{retry}",
            "Novas tentativas de transação feitas pelo ExecuteInTransactionAsync após erro TransientTransactionError.");

        internal const string DbSystemTag = "db.system.name";
        internal const string DbSystemValue = "mongodb";
        internal const string CollectionTag = "db.collection.name";
        internal const string RepositoryTag = "marraia.repository";
        internal const string MethodTag = "marraia.repository.method";
        internal const string InTransactionTag = "marraia.in_transaction";
        internal const string ErrorTypeTag = "error.type";
        internal const string OutcomeTag = "marraia.transaction.outcome";
        internal const string AttemptTag = "marraia.transaction.attempt";

        /// <summary>
        /// Executa uma operação de repositório dentro de um span "<c>Repositorio.Metodo</c>" e registra a duração
        /// em <c>marraia.mongodb.operation.duration</c>.
        /// </summary>
        internal static async Task<T> MeasureOperationAsync<T>(string repository,
                                                               string? method,
                                                               string collection,
                                                               bool inTransaction,
                                                               Func<Task<T>> body)
        {
            var measure = OperationDuration.Enabled;
            if (!measure && !Source.HasListeners())
                return await body().ConfigureAwait(false);

            method = string.IsNullOrEmpty(method) ? "unknown" : method;

            using var activity = Source.StartActivity($"{repository}.{method}", ActivityKind.Internal);
            activity?.SetTag(DbSystemTag, DbSystemValue);
            activity?.SetTag(CollectionTag, collection);
            activity?.SetTag(RepositoryTag, repository);
            activity?.SetTag(MethodTag, method);
            activity?.SetTag(InTransactionTag, inTransaction);

            var start = Stopwatch.GetTimestamp();
            string? errorType = null;
            try
            {
                return await body().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                errorType = GetErrorType(ex);
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                activity?.SetTag(ErrorTypeTag, errorType);
                throw;
            }
            finally
            {
                if (measure)
                {
                    var tags = new TagList
                    {
                        { DbSystemTag, DbSystemValue },
                        { CollectionTag, collection },
                        { RepositoryTag, repository },
                        { MethodTag, method },
                        { InTransactionTag, inTransaction }
                    };
                    if (errorType != null)
                        tags.Add(ErrorTypeTag, errorType);

                    OperationDuration.Record(ElapsedSeconds(start), tags);
                }
            }
        }

        /// <summary>
        /// Inicia o span de uma transação. Com <paramref name="makeCurrent"/> = false, o span não vira o "atual"
        /// (BeginTransaction retorna antes das operações, então ele não pode ser pai delas).
        /// </summary>
        internal static Activity? StartTransactionActivity(bool makeCurrent, int? attempt = null)
        {
            if (!Source.HasListeners())
                return null;

            var previous = Activity.Current;
            var activity = Source.StartActivity("MongoUnitOfWork.Transaction", ActivityKind.Internal);
            if (!makeCurrent)
                Activity.Current = previous;

            activity?.SetTag(DbSystemTag, DbSystemValue);
            if (attempt.HasValue)
                activity?.SetTag(AttemptTag, attempt.Value);

            return activity;
        }

        internal static void RecordTransaction(long startTimestamp, string outcome)
        {
            if (!TransactionDuration.Enabled)
                return;

            TransactionDuration.Record(ElapsedSeconds(startTimestamp), new TagList
            {
                { DbSystemTag, DbSystemValue },
                { OutcomeTag, outcome }
            });
        }

        internal static void RecordRetry(Activity? activity, Exception exception, int attempt)
        {
            var errorType = GetErrorType(exception);

            TransactionRetries.Add(1, new KeyValuePair<string, object?>(DbSystemTag, DbSystemValue),
                                      new KeyValuePair<string, object?>(ErrorTypeTag, errorType));

            activity?.AddEvent(new ActivityEvent("transaction.retry", tags: new ActivityTagsCollection
            {
                { AttemptTag, attempt },
                { ErrorTypeTag, errorType }
            }));
        }

        /// <summary>
        /// Código do erro do MongoDb (ex.: "WriteConflict", "DuplicateKey" ou o número), quando houver;
        /// senão, o tipo da exceção.
        /// </summary>
        internal static string GetErrorType(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                switch (current)
                {
                    case MongoCommandException command when !string.IsNullOrEmpty(command.CodeName):
                        return command.CodeName;
                    case MongoCommandException command:
                        return command.Code.ToString();
                    case MongoWriteException write when write.WriteError != null:
                        return write.WriteError.Category == ServerErrorCategory.DuplicateKey
                            ? "DuplicateKey"
                            : write.WriteError.Code.ToString();
                }
            }

            return exception.GetType().FullName ?? exception.GetType().Name;
        }

        internal static double ElapsedSeconds(long startTimestamp)
            => (Stopwatch.GetTimestamp() - startTimestamp) / (double)Stopwatch.Frequency;
    }
}
