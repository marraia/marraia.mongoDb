using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Repositories.Interfaces;
using MongoDB.Driver;

namespace Marraia.MongoDb.Repositories
{
    /// <summary>
    /// Repositório com CRUD, consultas por filtro, paginação e contagem prontos.
    /// Todos os métodos são virtuais e podem ser sobrescritos.
    /// </summary>
    public abstract class RepositoryBase<TEntity, TKey>
        : RepositoryStandard<TEntity, TKey>, IRepositoryBase<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        protected RepositoryBase(IMongoContext context)
            : base(context)
        {
        }

        public virtual async Task InsertAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            await Collection
                    .InsertOneAsync(entity, options: null, cancellationToken)
                    .ConfigureAwait(false);
        }

        public virtual async Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        {
            if (entities is null)
                throw new ArgumentNullException(nameof(entities));

            var list = entities as IReadOnlyCollection<TEntity> ?? entities.ToList();

            // O driver lança exceção com lista vazia.
            if (list.Count == 0)
                return;

            await Collection
                    .InsertManyAsync(list, options: null, cancellationToken)
                    .ConfigureAwait(false);
        }

        public virtual async Task<bool> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            var result = await Collection
                                .ReplaceOneAsync(FilterById(entity.Id), entity, new ReplaceOptions(), cancellationToken)
                                .ConfigureAwait(false);

            // Com write concern sem confirmação (w:0) o servidor não informa a contagem.
            return !result.IsAcknowledged || result.MatchedCount > 0;
        }

        public virtual async Task UpsertAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            await Collection
                    .ReplaceOneAsync(FilterById(entity.Id), entity, new ReplaceOptions { IsUpsert = true }, cancellationToken)
                    .ConfigureAwait(false);
        }

        public virtual async Task<bool> DeleteAsync(TKey id, CancellationToken cancellationToken = default)
        {
            var result = await Collection
                                .DeleteOneAsync(FilterById(id), cancellationToken)
                                .ConfigureAwait(false);

            return !result.IsAcknowledged || result.DeletedCount > 0;
        }

        public virtual async Task<TEntity?> GetByIdAsync(TKey id, CancellationToken cancellationToken = default)
        {
            return await Collection
                            .Find(FilterById(id))
                            .FirstOrDefaultAsync(cancellationToken)
                            .ConfigureAwait(false);
        }

        public virtual async Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return await Collection
                            .Find(Builders<TEntity>.Filter.Empty)
                            .ToListAsync(cancellationToken)
                            .ConfigureAwait(false);
        }

        public virtual async Task<IReadOnlyList<TEntity>> FindAsync(Expression<Func<TEntity, bool>> filter,
                                                                    CancellationToken cancellationToken = default)
        {
            if (filter is null)
                throw new ArgumentNullException(nameof(filter));

            return await Collection
                            .Find(filter)
                            .ToListAsync(cancellationToken)
                            .ConfigureAwait(false);
        }

        public virtual async Task<PagedResult<TEntity>> GetPagedAsync(int page,
                                                                      int pageSize,
                                                                      Expression<Func<TEntity, bool>>? filter = null,
                                                                      Expression<Func<TEntity, object>>? orderBy = null,
                                                                      bool descending = false,
                                                                      CancellationToken cancellationToken = default)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page), page, "A página começa em 1.");
            if (pageSize < 1)
                throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "O tamanho da página deve ser maior que zero.");

            var skip = (long)(page - 1) * pageSize;
            if (skip > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(page), page, "Página fora do intervalo suportado.");

            var mongoFilter = ToFilter(filter);

            var sort = orderBy is null
                ? (descending ? Builders<TEntity>.Sort.Descending(x => x.Id) : Builders<TEntity>.Sort.Ascending(x => x.Id))
                : (descending ? Builders<TEntity>.Sort.Descending(orderBy) : Builders<TEntity>.Sort.Ascending(orderBy));

            // Contagem e página em sequência (não em paralelo), para funcionar também dentro de uma sessão/transação.
            var total = await Collection
                                .CountDocumentsAsync(mongoFilter, options: null, cancellationToken)
                                .ConfigureAwait(false);

            var items = await Collection
                                .Find(mongoFilter)
                                .Sort(sort)
                                .Skip((int)skip)
                                .Limit(pageSize)
                                .ToListAsync(cancellationToken)
                                .ConfigureAwait(false);

            return new PagedResult<TEntity>(items, page, pageSize, total);
        }

        public virtual async Task<long> CountAsync(Expression<Func<TEntity, bool>>? filter = null,
                                                   CancellationToken cancellationToken = default)
        {
            return await Collection
                            .CountDocumentsAsync(ToFilter(filter), options: null, cancellationToken)
                            .ConfigureAwait(false);
        }

        public virtual async Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> filter,
                                                    CancellationToken cancellationToken = default)
        {
            if (filter is null)
                throw new ArgumentNullException(nameof(filter));

            var count = await Collection
                                .CountDocumentsAsync(ToFilter(filter), new CountOptions { Limit = 1 }, cancellationToken)
                                .ConfigureAwait(false);

            return count > 0;
        }
    }
}
