using System.Collections.Generic;
using AGGridParameters.Models;

namespace AGGridParameters
{
    public class AgGridParameterModel
    {
        public int StartRow { get; set; }
        public int EndRow { get; set; }

        public List<SortModel> SortModel { get; set; }
        public dynamic FilterModel { get; set; }

        public List<ColumnFilterModel> Filters
        {
            get
            {
                var filterList = new List<ColumnFilterModel>();

                foreach (var x in FilterModel)
                {
                    var filter = new ColumnFilterModel();
                    filter.Name = x.Name;
                    filter.Type = x.First.type;
                    filter.Filter = x.First.filter;

                    filterList.Add(filter);
                }

                return filterList;
            }
        }
    }
}