using System.Linq;

namespace AGGridParameters.Models
{
    public class AgGridResultsSet<T>
    {
        public IQueryable<T> Data { get; set; }
        public int LastRow { get; set; }
        public int Total { get; set; }
    }
}