using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Marraia.MongoDb.Core
{
    /// <summary>
    /// Entidade com identidade pelo Id. <typeparamref name="TKey"/> pode ser qualquer tipo aceito pelo MongoDb
    /// como _id, por exemplo <c>Guid</c>, <c>ObjectId</c>, <c>string</c>, <c>int</c> ou <c>long</c>.
    /// Duas entidades são iguais quando são do mesmo tipo e têm o mesmo Id já atribuído.
    /// Uma entidade nova (Id ainda com o valor padrão: <c>null</c>, <c>Guid.Empty</c>, <c>ObjectId.Empty</c>, 0)
    /// só é igual a ela mesma.
    /// </summary>
    /// <remarks>
    /// Com Id vazio, o Id é gerado no Insert: <c>Guid</c> e <c>ObjectId</c> pelo driver do MongoDb, e
    /// <c>string</c> (null ou vazio) como um ObjectId em texto (gravado como string). Outros tipos
    /// (ex.: <c>int</c>) precisam ter o Id atribuído antes de inserir.
    /// </remarks>
    public abstract class Entity<TKey>
    {
        public TKey Id { get; protected set; } = default!;

        /// <summary>true enquanto o Id ainda tem o valor padrão (entidade ainda não persistida/identificada).</summary>
        protected bool IsTransient => Id is null
                                      || (Id is string text && text.Length == 0)
                                      || EqualityComparer<TKey>.Default.Equals(Id, default!);

        public static bool operator !=(Entity<TKey>? a, Entity<TKey>? b)
        {
            return !(a == b);
        }

        public static bool operator ==(Entity<TKey>? a, Entity<TKey>? b)
        {
            if (ReferenceEquals(a, null) && ReferenceEquals(b, null))
                return true;
            if (ReferenceEquals(a, null) || ReferenceEquals(b, null))
                return false;

            return a.Equals(b);
        }

        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj))
                return true;
            if (!(obj is Entity<TKey> other))
                return false;

            // Tipos diferentes (ex.: Cliente e Pedido com o mesmo Id) nunca são iguais.
            if (GetType() != other.GetType())
                return false;

            // Entidades novas ainda não têm identidade: só são iguais por referência (já tratado acima).
            if (IsTransient || other.IsTransient)
                return false;

            return EqualityComparer<TKey>.Default.Equals(Id, other.Id);
        }

        public override int GetHashCode()
        {
            // Entidade nova: hash por referência, coerente com Equals. Observação: como em qualquer entidade
            // identificada pelo Id, não altere o Id de um objeto que já esteja dentro de um HashSet/Dictionary.
            if (IsTransient)
                return RuntimeHelpers.GetHashCode(this);

            unchecked
            {
                return GetType().GetHashCode() * 907 + Id!.GetHashCode();
            }
        }
    }
}
