using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.UoW.Interfaces;
using MongoDB.Driver;

namespace Marraia.MongoDb.Repositories
{
    /// <summary>
    /// Repositório com CRUD, consultas por filtro, paginação e contagem prontos.
    /// Todos os métodos são virtuais e podem ser sobrescritos. Com a <see cref="IMongoUnitOfWork"/> no construtor,
    /// todos participam da transação ativa.
    /// </summary>
    public abstract class RepositoryBase<TEntity, TKey>
        : RepositoryStandard<TEntity, TKey>, IRepositoryBase<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        /// <inheritdoc cref="RepositoryStandard{TEntity, TKey}(IMongoContext)"/>
        protected RepositoryBase(IMongoContext context)
            : base(context)
        {
        }

        /// <inheritdoc cref="RepositoryStandard{TEntity, TKey}(IMongoContext, IMongoUnitOfWork)"/>
        protected RepositoryBase(IMongoContext context, IMongoUnitOfWork unitOfWork)
            : base(context, unitOfWork)
        {
        }

        public virtual Task InsertAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            return MeasureAsync(() =>
            {
                var session = Session;
                return session is null
                    ? Collection.InsertOneAsync(entity, options: null, cancellationToken)
                    : Collection.InsertOneAsync(session, entity, options: null, cancellationToken);
            });
        }

        public virtual Task InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        {
            if (entities is null)
                throw new ArgumentNullException(nameof(entities));

            var list = entities as IReadOnlyCollection<TEntity> ?? entities.ToList();

            // O driver lança exceção com lista vazia.
            if (list.Count == 0)
                return Task.CompletedTask;

            return MeasureAsync(() =>
            {
                var session = Session;
                return session is null
                    ? Collection.InsertManyAsync(list, options: null, cancellationToken)
                    : Collection.InsertManyAsync(session, list, options: null, cancellationToken);
            });
        }

        public virtual Task<bool> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            return MeasureAsync(async () =>
            {
                var result = await ReplaceAsync(entity, new ReplaceOptions(), cancellationToken).ConfigureAwait(false);

                // Com write concern sem confirmação (w:0) o servidor não informa a contagem.
                return !result.IsAcknowledged || result.MatchedCount > 0;
            });
        }

        public virtual Task UpsertAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            return MeasureAsync(() => ReplaceAsync(entity, new ReplaceOptions { IsUpsert = true }, cancellationToken));
        }

        public virtual Task<bool> DeleteAsync(TKey id, CancellationToken cancellationToken = default)
        {
            return MeasureAsync(async () =>
            {
                var session = Session;
                var result = session is null
                    ? await Collection.DeleteOneAsync(FilterById(id), cancellationToken).ConfigureAwait(false)
                    : await Collection.DeleteOneAsync(session, FilterById(id), options: null, cancellationToken).ConfigureAwait(false);

                return !result.IsAcknowledged || result.DeletedCount > 0;
            });
        }

        public virtual Task<TEntity?> GetByIdAsync(TKey id, CancellationToken cancellationToken = default)
        {
            return MeasureAsync<TEntity?>(async () =>
                await Find(FilterById(id))
                        .FirstOrDefaultAsync(cancellationToken)
                        .ConfigureAwait(false));
        }

        public virtual Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return MeasureAsync<IReadOnlyList<TEntity>>(async () =>
                await Find(Builders<TEntity>.Filter.Empty)
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false));
        }

        public virtual Task<IReadOnlyList<TEntity>> FindAsync(Expression<Func<TEntity, bool>> filter,
                                                              CancellationToken cancellationToken = default)
        {
            if (filter is null)
                throw new ArgumentNullException(nameof(filter));

            return MeasureAsync<IReadOnlyList<TEntity>>(async () =>
                await Find(filter)
                        .ToListAsync(cancellationToken)
                        .ConfigureAwait(false));
        }

        public virtual Task<PagedResult<TEntity>> GetPagedAsync(int page,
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

            return MeasureAsync(async () =>
            {
                // Contagem e página em sequência (não em paralelo): uma sessão não aceita operações simultâneas.
                var total = await CountCoreAsync(mongoFilter, options: null, cancellationToken).ConfigureAwait(false);

                var items = await Find(mongoFilter)
                                    .Sort(sort)
                                    .Skip((int)skip)
                                    .Limit(pageSize)
                                    .ToListAsync(cancellationToken)
                                    .ConfigureAwait(false);

                return new PagedResult<TEntity>(items, page, pageSize, total);
            });
        }

        public virtual Task<long> CountAsync(Expression<Func<TEntity, bool>>? filter = null,
                                             CancellationToken cancellationToken = default)
        {
            return MeasureAsync(() => CountCoreAsync(ToFilter(filter), options: null, cancellationToken));
        }

        public virtual Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> filter,
                                              CancellationToken cancellationToken = default)
        {
            if (filter is null)
                throw new ArgumentNullException(nameof(filter));

            return MeasureAsync(async () =>
                await CountCoreAsync(ToFilter(filter), new CountOptions { Limit = 1 }, cancellationToken).ConfigureAwait(false) > 0);
        }

        private Task<ReplaceOneResult> ReplaceAsync(TEntity entity, ReplaceOptions options, CancellationToken cancellationToken)
        {
            var session = Session;
            return session is null
                ? Collection.ReplaceOneAsync(FilterById(entity.Id), entity, options, cancellationToken)
                : Collection.ReplaceOneAsync(session, FilterById(entity.Id), entity, options, cancellationToken);
        }

        private Task<long> CountCoreAsync(FilterDefinition<TEntity> filter, CountOptions? options, CancellationToken cancellationToken)
        {
            var session = Session;
            return session is null
                ? Collection.CountDocumentsAsync(filter, options, cancellationToken)
                : Collection.CountDocumentsAsync(session, filter, options, cancellationToken);
        }
    }
}
