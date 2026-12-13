using System;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace Marraia.MongoDb.UoW.Interfaces
{
    /// <summary>
    /// Unidade de trabalho: abre uma sessão do MongoDb com uma transação, que os repositórios do mesmo escopo
    /// (os que recebem a <see cref="IMongoUnitOfWork"/> no construtor) usam até o Commit ou Rollback.
    /// </summary>
    /// <remarks>
    /// Transações exigem MongoDb em replica set ou sharded cluster (um servidor standalone não aceita transações).
    /// Uma sessão não pode ser usada por operações em paralelo: dentro da transação, faça as operações em sequência.
    /// </remarks>
    public interface IMongoUnitOfWork : IDisposable, IAsyncDisposable
    {
        /// <summary>Sessão da transação ativa, ou <c>null</c> se não houver transação.</summary>
        IClientSessionHandle? Session { get; }

        /// <summary>true enquanto houver uma transação iniciada e ainda não confirmada/desfeita.</summary>
        bool HasActiveTransaction { get; }

        /// <summary>Inicia uma transação. Lança <see cref="InvalidOperationException"/> se já houver uma ativa.</summary>
        IMongoUnitOfWork BeginTransaction(TransactionOptions? options = null);

        /// <summary>Versão assíncrona de <see cref="BeginTransaction"/>.</summary>
        Task<IMongoUnitOfWork> BeginTransactionAsync(TransactionOptions? options = null,
                                                     CancellationToken cancellationToken = default);

        /// <summary>Confirma a transação ativa e encerra a sessão. Retorna false se não houver transação.</summary>
        bool Commit();

        /// <summary>Versão assíncrona de <see cref="Commit"/>.</summary>
        Task<bool> CommitAsync(CancellationToken cancellationToken = default);

        /// <summary>Desfaz a transação ativa e encerra a sessão. Retorna false se não houver transação.</summary>
        bool Rollback();

        /// <summary>Versão assíncrona de <see cref="Rollback"/>.</summary>
        Task<bool> RollbackAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Executa <paramref name="operation"/> dentro de uma transação: inicia, executa, confirma e, em caso de erro, desfaz.
        /// Se o erro for passageiro (<c>TransientTransactionError</c>, ex.: <c>WriteConflict</c>), desfaz e
        /// <b>repete a transação inteira</b>, até <see cref="TransactionRetryOptions.MaxRetries"/> vezes.
        /// A operação pode rodar mais de uma vez: coloque nela só acesso ao banco (nada de enviar e-mail, publicar mensagem etc.).
        /// </summary>
        Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation,
                                             TransactionRetryOptions? options = null,
                                             CancellationToken cancellationToken = default);

        /// <summary>Versão sem retorno de <see cref="ExecuteInTransactionAsync{T}"/>.</summary>
        Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation,
                                       TransactionRetryOptions? options = null,
                                       CancellationToken cancellationToken = default);
    }
}
