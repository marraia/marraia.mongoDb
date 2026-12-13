using System;
using MongoDB.Driver;

namespace Marraia.MongoDb.UoW
{
    /// <summary>Opções de <see cref="Interfaces.IMongoUnitOfWork.ExecuteInTransactionAsync{T}"/>.</summary>
    public class TransactionRetryOptions
    {
        /// <summary>
        /// Quantas vezes a transação inteira é repetida após um erro passageiro (marcado pelo servidor como
        /// <c>TransientTransactionError</c>, ex.: <c>WriteConflict</c> ou troca de primário). Também é o limite de
        /// novas tentativas do commit quando o resultado é desconhecido (<c>UnknownTransactionCommitResult</c>).
        /// Padrão: 3. Use 0 para não repetir.
        /// </summary>
        public int MaxRetries { get; set; } = 3;

        /// <summary>Espera base entre as tentativas; cresce a cada tentativa e recebe uma variação aleatória. Padrão: 100 ms.</summary>
        public TimeSpan BaseDelay { get; set; } = TimeSpan.FromMilliseconds(100);

        /// <summary>
        /// Read concern, write concern e read preference da transação. Padrão: <c>null</c>
        /// (os valores do <see cref="MongoClientSettings"/>).
        /// </summary>
        public TransactionOptions? TransactionOptions { get; set; }
    }
}
