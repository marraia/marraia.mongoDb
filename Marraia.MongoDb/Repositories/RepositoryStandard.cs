using System;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Marraia.MongoDb.Attributes;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Diagnostics;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.UoW.Interfaces;
using MongoDB.Driver;

namespace Marraia.MongoDb.Repositories
{
    /// <summary>
    /// Base para repositórios com consultas próprias: dá acesso à <see cref="Collection"/> da entidade,
    /// sem os métodos de CRUD prontos (para eles, herde de <see cref="RepositoryBase{TEntity, TKey}"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// O nome da collection é o do atributo <see cref="CollectionNameAttribute"/> na entidade ou,
    /// sem ele, o nome da classe. Para outro critério, sobrescreva <see cref="CollectionName"/>.
    /// </para>
    /// <para>
    /// Transações: o repositório participa da transação da <see cref="IMongoUnitOfWork"/> quando a recebe no
    /// construtor. Nas consultas próprias, use <see cref="Find(FilterDefinition{TEntity})"/> ou repasse a
    /// <see cref="Session"/> ao driver quando ela não for <c>null</c>.
    /// </para>
    /// </remarks>
    public abstract class RepositoryStandard<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        private readonly IMongoUnitOfWork? _unitOfWork;
        private IMongoCollection<TEntity>? _collection;

        /// <summary>Repositório sem transação: cada operação roda por conta própria.</summary>
        protected RepositoryStandard(IMongoContext context)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>
        /// Repositório que participa das transações de <paramref name="unitOfWork"/>
        /// (registrada como Scoped pelo <c>AddMongoDb</c>).
        /// </summary>
        protected RepositoryStandard(IMongoContext context, IMongoUnitOfWork unitOfWork)
            : this(context)
        {
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        }

        /// <summary>Contexto com o <see cref="IMongoClient"/> e o <see cref="IMongoDatabase"/>.</summary>
        protected IMongoContext Context { get; }

        /// <summary>Nome da collection da entidade.</summary>
        protected virtual string CollectionName => CollectionNameCache<TEntity>.Name;

        /// <summary>Collection da entidade (obtida uma vez por instância do repositório).</summary>
        protected virtual IMongoCollection<TEntity> Collection
            => _collection ??= Context.Database.GetCollection<TEntity>(CollectionName);

        /// <summary>
        /// Sessão da transação ativa da <see cref="IMongoUnitOfWork"/>, ou <c>null</c> sem transação
        /// (ou quando o repositório foi criado sem a UnitOfWork).
        /// </summary>
        protected IClientSessionHandle? Session => _unitOfWork?.Session;

        /// <summary>Consulta que participa da transação ativa, se houver.</summary>
        protected IFindFluent<TEntity, TEntity> Find(FilterDefinition<TEntity> filter)
        {
            var session = Session;
            return session is null ? Collection.Find(filter) : Collection.Find(session, filter);
        }

        /// <inheritdoc cref="Find(FilterDefinition{TEntity})"/>
        protected IFindFluent<TEntity, TEntity> Find(Expression<Func<TEntity, bool>> filter)
            => Find(ToFilter(filter));

        /// <summary>
        /// Executa uma consulta própria com a mesma telemetria dos métodos prontos
        /// (span "<c>Repositorio.Metodo</c>" e métrica <c>marraia.mongodb.operation.duration</c>).
        /// </summary>
        protected Task<T> MeasureAsync<T>(Func<Task<T>> operation, [CallerMemberName] string? method = null)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            return MarraiaMongoDbTelemetry.MeasureOperationAsync(GetType().Name, method, CollectionName, Session != null, operation);
        }

        /// <inheritdoc cref="MeasureAsync{T}(Func{Task{T}}, string)"/>
        protected Task MeasureAsync(Func<Task> operation, [CallerMemberName] string? method = null)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            return MeasureAsync<bool>(async () =>
            {
                await operation().ConfigureAwait(false);
                return true;
            }, method);
        }

        /// <summary>Filtro <c>_id == id</c>.</summary>
        protected static FilterDefinition<TEntity> FilterById(TKey id)
            => Builders<TEntity>.Filter.Eq(x => x.Id, id);

        /// <summary>Converte a expressão em filtro; <c>null</c> vira o filtro vazio (todos os documentos).</summary>
        protected static FilterDefinition<TEntity> ToFilter(Expression<Func<TEntity, bool>>? filter)
            => filter is null ? Builders<TEntity>.Filter.Empty : Builders<TEntity>.Filter.Where(filter);
    }
}
