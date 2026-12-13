using System;
using System.Reflection;

namespace Marraia.MongoDb.Attributes
{
    /// <summary>
    /// Define o nome da collection no MongoDb para a entidade. Sem o atributo, o nome da collection
    /// é o nome da classe (comportamento das versões anteriores).
    /// </summary>
    /// <example><c>[CollectionName("pessoas")] public class Person : Entity&lt;Guid&gt; { }</c></example>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public sealed class CollectionNameAttribute : Attribute
    {
        public CollectionNameAttribute(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Informe o nome da collection.", nameof(name));

            Name = name;
        }

        public string Name { get; }
    }

    /// <summary>Nome da collection por entidade, calculado uma única vez por tipo.</summary>
    internal static class CollectionNameCache<TEntity>
    {
        public static readonly string Name =
            typeof(TEntity).GetCustomAttribute<CollectionNameAttribute>(inherit: true)?.Name
            ?? typeof(TEntity).Name;
    }
}
