using System;
using System.Collections.Generic;

namespace Marraia.MongoDb.Core
{
    /// <summary>Uma página de resultados e o total de documentos que atendem ao filtro.</summary>
    public sealed class PagedResult<T>
    {
        public PagedResult(IReadOnlyList<T> items, int page, int pageSize, long totalCount)
        {
            Items = items ?? throw new ArgumentNullException(nameof(items));
            Page = page;
            PageSize = pageSize;
            TotalCount = totalCount;
            TotalPages = pageSize <= 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        }

        /// <summary>Documentos da página.</summary>
        public IReadOnlyList<T> Items { get; }

        /// <summary>Número da página, começando em 1.</summary>
        public int Page { get; }

        public int PageSize { get; }

        /// <summary>Total de documentos que atendem ao filtro (todas as páginas).</summary>
        public long TotalCount { get; }

        public int TotalPages { get; }

        public bool HasPreviousPage => Page > 1;

        public bool HasNextPage => Page < TotalPages;
    }
}
