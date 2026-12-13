using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Marraia.MongoDb.Core;

namespace Marraia.MongoDb.Repositories.Interfaces
{
    public interface IRepositoryBase<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        /// <summary>Insere a entidade. Com Id <c>Guid</c>/<c>ObjectId</c> vazio, o driver gera o Id.</summary>
        Task InsertAsync(TEntity entity, CancellationToken cancellationToken = default);

        /// <summary>Insere várias entidades numa única operação. Lista vazia não faz nada.</summary>
        Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

        /// <summary>Substitui o documento com o mesmo Id. Retorna false se o Id não existir.</summary>
        Task<bool> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default);

        /// <summary>Substitui o documento com o mesmo Id ou insere, se o Id não existir.</summary>
        Task UpsertAsync(TEntity entity, CancellationToken cancellationToken = default);

        /// <summary>Exclui o documento pelo Id. Retorna false se o Id não existir.</summary>
        Task<bool> DeleteAsync(TKey id, CancellationToken cancellationToken = default);

        Task<TEntity?> GetByIdAsync(TKey id, CancellationToken cancellationToken = default);

        /// <summary>Todos os documentos da collection. Em collections grandes, prefira <see cref="GetPagedAsync"/>.</summary>
        Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken cancellationToken = default);

        /// <summary>Documentos que atendem ao filtro (ex.: <c>p =&gt; p.Name == "Ana"</c>).</summary>
        Task<IReadOnlyList<TEntity>> FindAsync(Expression<Func<TEntity, bool>> filter,
                                               CancellationToken cancellationToken = default);

        /// <summary>
        /// Uma página de documentos (<paramref name="page"/> começa em 1) e o total que atende ao filtro.
        /// Sem <paramref name="orderBy"/>, ordena pelo Id, para que as páginas sejam estáveis.
        /// </summary>
        Task<PagedResult<TEntity>> GetPagedAsync(int page,
                                                 int pageSize,
                                                 Expression<Func<TEntity, bool>>? filter = null,
                                                 Expression<Func<TEntity, object>>? orderBy = null,
                                                 bool descending = false,
                                                 CancellationToken cancellationToken = default);

        /// <summary>Quantidade de documentos que atendem ao filtro (sem filtro: todos).</summary>
        Task<long> CountAsync(Expression<Func<TEntity, bool>>? filter = null,
                              CancellationToken cancellationToken = default);

        /// <summary>true se existe ao menos um documento que atende ao filtro.</summary>
        Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> filter,
                               CancellationToken cancellationToken = default);
    }
}
