using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using AGGridParameters.Attributes;
using AGGridParameters.Models;
using LinqKit;

namespace AGGridParameters
{
    public static class LegacyAgGridResult
    {
        public static AgGridResultsSet<T> ToLegacyAgGridResultsSet<T>(this IQueryable<T> data, AgGridParameterModel parameters) where T : class
        {
            data = data.AsExpandable();
            AgGridResultsSet<T> result = new AgGridResultsSet<T>();
            result.Total = data.Count();

            List<PropertyInfo> computedPropertyList = new List<PropertyInfo>();

            Tuple<string, string> sorting = new Tuple<string, string>(parameters.SortModel?.FirstOrDefault()?.ColId ?? "Id", parameters.SortModel?.FirstOrDefault()?.Sort ?? "desc");
            var sortedProperty = typeof(T).GetProperty(sorting.Item1);
            ComputedFilterAttribute sortComputed = (ComputedFilterAttribute)Attribute.GetCustomAttribute(sortedProperty, typeof(ComputedFilterAttribute));
            ComputedSortAttribute hasComputedSortAttribute = (ComputedSortAttribute)Attribute.GetCustomAttribute(sortedProperty, typeof(ComputedSortAttribute));

            if (sortComputed != null || hasComputedSortAttribute != null || computedPropertyList.Any())
            {
                data = data.ToList().AsQueryable();
            }
            if (computedPropertyList.Any())
            {
                foreach (var p in computedPropertyList)
                {
                    var filter = parameters.Filters.Single(e => e.Name == p.Name);

                    if (p.PropertyType == typeof(bool))
                    {
                        bool? f;

                        if (filter.Filter.ToLower().Contains("t"))
                        {
                            f = true;
                            data = data.Where($"{p.Name}.Equals(@0)", f);
                        }
                        if (filter.Filter.ToLower().Contains("f"))
                        {
                            f = false;
                            data = data.Where($"{p.Name}.Equals(@0)", f);
                        }


                    }
                    else if (p.PropertyType == typeof(DateTime))
                    {
                        data = data.Where($"{p.Name}.Equals(@0)", DateTime.Parse(filter.Filter));

                    }
                    else
                    {
                        if (filter.Type == "equals")
                        {
                            data = data.Where($"{p.Name}.Equals(@0)", filter.Filter);
                        }
                        if (filter.Type == "contains")
                        {
                            data = data.Where($"{p.Name}.Contains(@0)", filter.Filter);
                        }

                    }

                }
            }
            if (hasComputedSortAttribute != null)
            {
                StringBuilder sb = new StringBuilder();

                for (int i = 0; i < hasComputedSortAttribute.PropertiesToSort.Length; i++)
                {
                    if (i > 0)
                    {
                        sb.Append($", ");
                    }
                    sb.Append($"{hasComputedSortAttribute.PropertiesToSort[i]} {sorting.Item2}");
                }

                data = data.OrderBy(sb.ToString());
            }
            else
            {
                data = data.OrderBy($"{sorting.Item1} {sorting.Item2}");
            }
            result.Data = data.Skip(parameters.StartRow)
                .Take(parameters.EndRow - parameters.StartRow).AsQueryable();

            result.LastRow = data.Count();
            return result;
        }

        private static bool ComputedPropertiesCalc<T>(PropertyInfo property, List<PropertyInfo> computedPropertyList) where T : class
        {
            ComputedFilterAttribute computedFilterAttribute =
                (ComputedFilterAttribute)Attribute.GetCustomAttribute(property, typeof(ComputedFilterAttribute));


            if (computedFilterAttribute != null)
            {
                computedPropertyList.Add(property);
                return true;
            }
            return false;
        }

        private static bool UserSearchFilter<T>(ref IQueryable<T> data, PropertyInfo property, ParameterExpression parameterId,
            ColumnFilterModel filteredColumn) where T : class
        {
            return true;
            //UserSearchFilterAttribute userSearchFilterAttribute =
            //    (UserSearchFilterAttribute)Attribute.GetCustomAttribute(property, typeof(UserSearchFilterAttribute));
            //if (userSearchFilterAttribute != null)
            //{
            //    //TODO: Fix this so you don't need to search for a random blank row.
            //    Expression<Func<T, bool>> lambda =
            //        Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Constant(0), Expression.Constant(1)),
            //            parameterId);

            //    //var sids = GetSidsToSearch(filteredColumn.Filter, filteredColumn.Type == "equals");

            //    if (filteredColumn.Filter.Contains("??"))
            //    {
            //        //search for nulls!

            //        lambda = lambda.Or(Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.PropertyOrField(parameterId, userSearchFilterAttribute.PropertyToSearch), Expression.Constant(null, typeof(string))), parameterId))
            //                       .Or(Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.PropertyOrField(parameterId, userSearchFilterAttribute.PropertyToSearch), Expression.Constant("", typeof(string))), parameterId));

            //        data = data.Where(lambda);

            //    }

            //    return true;
            //}
            //return false;
        }

        [Obsolete("Removed due to it being too slow.")]
        private static string[] GetSidsToSearch(string searchTerm, bool isEquals)
        {

            return null;
            //UserRepository ur = new UserRepository();
            //if (isEquals)
            //{
            //    return ur.GetUsers(searchTerm).Take(5).Select(e => e.Sid).ToArray();
            //}

            //return ur.GetUsers(searchTerm).Take(25).Select(e => e.Sid).ToArray();

        }

        public static IQueryable<T> SearchAllFields<T>(this IQueryable<T> query, string searchTerm)
        {
            var param = Expression.Parameter(typeof(T));

            var predicate = PredicateBuilder.New<T>();

            foreach (var fieldName in GetEntityFieldsToCompareTo<T>())
            {
                var propertyToSearch = Expression.PropertyOrField(param, fieldName);

                if (propertyToSearch.Type.Name == "String")
                {
                    predicate = predicate.Or(Expression.Lambda<Func<T, bool>>(
                        Expression.Call(Expression.PropertyOrField(param, fieldName), "Contains", null, Expression.Constant(searchTerm)), param));
                }
                else
                {
                    //Used for partial matches on dates, ints and decimals
                    var convertedExpression = Expression.Call(Expression.Convert(propertyToSearch, typeof(object)), typeof(object).GetMethod("ToString"));

                    predicate = predicate.Or(Expression.Lambda<Func<T, bool>>(
                        Expression.Call(convertedExpression, "Contains", null, Expression.Constant(searchTerm)), param));
                }
            }

            return query.Where(predicate);
        }

        private static IEnumerable<string> GetEntityFieldsToCompareTo<TEntity>()
        {
            Type entityType = typeof(TEntity);

            var fields = entityType.GetFields()
                .Where(f => f.FieldType == typeof(Int32) || f.FieldType == typeof(string) || f.FieldType == typeof(Decimal) || f.FieldType == (typeof(Guid)))
                .Select(f => f.Name);

            var properties = entityType.GetProperties()
                .Where(p => p.PropertyType == typeof(Int32) || p.PropertyType == typeof(string) || p.PropertyType == typeof(Decimal) || p.PropertyType == typeof(Guid))
                .Select(p => p.Name);



            return fields.Concat(properties);
        }
    }
}