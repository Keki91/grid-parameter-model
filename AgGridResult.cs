using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Reflection;
using AGGridParameters.Models;
using LinqKit;

namespace AGGridParameters
{
    public static class AgGridResult
    {
        public static AgGridResultsSet<T> ToAgGridResultsSet<T>(this IQueryable<T> data, AgGridParameterModel parameters) where T : class
        {
            data = data.AsExpandable();
            var resultSet = new AgGridResultsSet<T> { Total = data.Count() };

            data = ApplyFilter(data, parameters);
            data = ApplySort(data, parameters);

            resultSet.Data = data
                .Skip(parameters.StartRow)
                .Take(parameters.EndRow - parameters.StartRow)
                .ToList()
                .AsQueryable();

            resultSet.LastRow = data.Count();

            return resultSet;
        }

        private static IQueryable<T> ApplySort<T>(IQueryable<T> data, AgGridParameterModel parameters) where T : class
        {
            List<Tuple<string, string>> sorting = new List<Tuple<string, string>>();
            if (parameters.SortModel != null && parameters.SortModel.Any())
            {
                foreach (var p in parameters.SortModel)
                {
                    sorting.Add(new Tuple<string, string>(p.ColId, p.Sort));
                }

                var temp = data.OrderBy($"{sorting.ElementAt(0).Item1} {sorting.ElementAt(0).Item2}");
                // Remove the first record to prevent duplicate.
                sorting.RemoveAt(0);

                foreach (var param in sorting)
                {
                    temp = temp.ThenBy($"{param.Item1} {param.Item2}");
                }

                data = temp;
            }

            return data;
        }

        private static IQueryable<T> ApplyFilter<T>(IQueryable<T> data, AgGridParameterModel parameters) where T : class
        {
            foreach (var filteredColumn in parameters.Filters.Where(c => !string.IsNullOrEmpty(c.Filter)))
            {
                var property = typeof(T).GetProperty(filteredColumn.Name);
                var parameterId = Expression.Parameter(typeof(T), "x");
                var propertyToSearch = Expression.PropertyOrField(parameterId, filteredColumn.Name);

                if (propertyToSearch.Type.Name == "String")
                {
                    data = (IQueryable<T>)StringFilter(data, filteredColumn, parameterId, propertyToSearch);
                }
                else if (propertyToSearch.Type.AssemblyQualifiedName != null &&
                         propertyToSearch.Type.AssemblyQualifiedName.Contains("DateTime"))
                {
                    data = (IQueryable<T>)DateFilter(data, filteredColumn, propertyToSearch, parameterId);
                }
                else if (propertyToSearch.Type.Name == "Boolean")
                {
                    data = (IQueryable<T>)BoolFilter(data, propertyToSearch, filteredColumn, parameterId);
                }
                else if (propertyToSearch.Type.Name == "Int32" || propertyToSearch.Type.Name == "Int16" || propertyToSearch.Type.Name == "Int64")
                {
                    data = (IQueryable<T>)IntFilter(data, propertyToSearch, filteredColumn, parameterId);
                }
                else
                {
                    data = (IQueryable<T>)GenericFilter(data, propertyToSearch, filteredColumn, parameterId);
                }
            }

            data = ParseAgGridDates(data, parameters);

            return data;
        }



        private static IQueryable<T> ParseAgGridDates<T>(IQueryable<T> data, AgGridParameterModel parameters) where T : class
        {
            // Parsing for AgGridDateFormats
            foreach (var item in parameters.FilterModel)
            {
                if (item.Value == null)
                    continue;

                Dictionary<string, object> filterDetails = item.Value.ToObject<Dictionary<string, object>>();

                if (filterDetails["filterType"] != null && filterDetails["filterType"].ToString() == "date")
                {
                    string fieldName = item.Name;

                    // Only "equals" operator implemented (not implemented: notEqual, lessThanOrEqual, greaterThan, greaterThanOrEqual and inRange)
                    //  - Equals operator only uses dateFrom key
                    if (filterDetails["type"] != null && filterDetails["type"].ToString() == "equals" &&
                        filterDetails["dateFrom"] != null)
                    {
                        DateTime parsedDate;
                        bool success = DateTime.TryParse((string)filterDetails["dateFrom"], out parsedDate);
                        if (success)
                        {
                            var parameterId = Expression.Parameter(typeof(T), "x");
                            var propertyToSearch = Expression.PropertyOrField(parameterId, fieldName);

                            var ex = Expression.Convert(propertyToSearch, typeof(DateTime));

                            var dayStart = new DateTime(parsedDate.Year, parsedDate.Month, parsedDate.Day, 0, 0, 0, 0);
                            var dayEnd = new DateTime(parsedDate.Year, parsedDate.Month, parsedDate.Day, 23, 59, 59, 999);
                            var left = Expression.Lambda<Func<T, bool>>(
                                Expression.GreaterThanOrEqual(ex, Expression.Constant(dayStart)), parameterId);
                            var right = Expression.Lambda<Func<T, bool>>(
                                Expression.LessThanOrEqual(ex, Expression.Constant(dayEnd)), parameterId);

                            data = data.Where(left).Where(right);
                        }
                    }
                }
            }

            return data;
        }

        private static IQueryable GenericFilter<T>(IQueryable<T> data, MemberExpression propertyToSearch,
            ColumnFilterModel filteredColumn, ParameterExpression parameterId) where T : class
        {
            //Partial matches on Guids, ints, decimals etc.
            var convertedExpression = Expression.Call(Expression.Convert(propertyToSearch, typeof(object)), typeof(object).GetMethod("ToString"));

            if (filteredColumn.Type == "equals")
            {
                MethodInfo equalsMethod = typeof(string).GetMethod("Equals", new[] { typeof(string) });
                data = data.Where(Expression.Lambda<Func<T, bool>>(Expression.Call(convertedExpression, equalsMethod, Expression.Constant(filteredColumn.Filter)), parameterId));
            }
            else
            {
                data = data.Where(Expression.Lambda<Func<T, bool>>(Expression.Call(convertedExpression, "Contains", null, Expression.Constant(filteredColumn.Filter)), parameterId));
            }

            return data;
        }

        private static IQueryable IntFilter<T>(IQueryable<T> data, MemberExpression propertyToSearch, ColumnFilterModel filteredColumn, ParameterExpression parameterId) where T : class
        {
            Expression conversion = Expression.Convert(propertyToSearch, typeof(int));
            MethodInfo equalsMethod = typeof(int).GetMethod("Equals", new[] { typeof(int) });
            MethodCallExpression body = Expression.Call(conversion, equalsMethod, Expression.Constant(Convert.ToInt32(filteredColumn.Filter)));
            Expression<Func<T, bool>> lambda = Expression.Lambda<Func<T, bool>>(body, parameterId);
            data = data.Where(lambda);
            return data;
        }

        private static IQueryable BoolFilter<T>(IQueryable<T> data, MemberExpression propertyToSearch,
            ColumnFilterModel filteredColumn, ParameterExpression parameterId) where T : class
        {
            // Filter by boolean column (should always use 'Equals' filter type)
            Expression conversion = Expression.Convert(propertyToSearch, typeof(bool));
            MethodInfo equalsMethod = typeof(bool).GetMethod("Equals", new[] { typeof(bool) });
            MethodCallExpression body = Expression.Call(conversion, equalsMethod, Expression.Constant(Convert.ToBoolean(filteredColumn.Filter)));
            Expression<Func<T, bool>> lambda = Expression.Lambda<Func<T, bool>>(body, parameterId);
            data = data.Where(lambda);
            return data;
        }

        private static IQueryable DateFilter<T>(IQueryable<T> data, ColumnFilterModel filteredColumn,
            MemberExpression propertyToSearch, ParameterExpression parameterId) where T : class
        {
            DateTime? parsedDate = null;
            DateTime d2;
            bool success = DateTime.TryParse(filteredColumn.Filter, out d2);
            if (success) parsedDate = d2;

            if (parsedDate != null)
            {
                var ex = Expression.Convert(propertyToSearch, typeof(DateTime));

                switch (filteredColumn.Type.ToLower())
                {
                    case "equals":
                        var equal = Expression.Lambda<Func<T, bool>>(
                            Expression.Equal(ex, Expression.Constant((DateTime)parsedDate)), parameterId);
                        data = data.Where(equal);
                        break;
                    case "notEqual":
                        var notEqual = Expression.Lambda<Func<T, bool>>(
                            Expression.NotEqual(ex, Expression.Constant((DateTime)parsedDate)), parameterId);
                        data = data.Where(notEqual);
                        break;
                    case "lessthanorequal":
                        var lessOrEqual =
                            Expression.Lambda<Func<T, bool>>(
                                Expression.LessThanOrEqual(ex, Expression.Constant(parsedDate)), parameterId);
                        data = data.Where(lessOrEqual);
                        break;
                    case "lessthan":
                        var less = Expression.Lambda<Func<T, bool>>(
                            Expression.LessThan(ex, Expression.Constant(parsedDate)), parameterId);
                        data = data.Where(less);
                        break;
                    case "greaterthanorequal":
                        var greaterOrEqual = Expression.Lambda<Func<T, bool>>(
                            Expression.GreaterThanOrEqual(ex, Expression.Constant(parsedDate)), parameterId);
                        data = data.Where(greaterOrEqual);
                        break;
                    case "greaterthan":
                        var greater =
                            Expression.Lambda<Func<T, bool>>(
                                Expression.GreaterThan(ex, Expression.Constant(parsedDate)), parameterId);
                        data = data.Where(greater);
                        break;
                    default:
                        var dayStart = new DateTime(parsedDate.Value.Year, parsedDate.Value.Month, parsedDate.Value.Day,
                            0, 0, 0, 0);
                        var dayEnd = new DateTime(parsedDate.Value.Year, parsedDate.Value.Month, parsedDate.Value.Day,
                            23, 59, 59, 999);
                        var left = Expression.Lambda<Func<T, bool>>(
                            Expression.GreaterThanOrEqual(ex, Expression.Constant(dayStart)), parameterId);
                        var right = Expression.Lambda<Func<T, bool>>(
                            Expression.LessThanOrEqual(ex, Expression.Constant(dayEnd)), parameterId);
                        data = data.Where(left).Where(right);
                        break;
                }
            }

            return data;
        }

        private static IQueryable StringFilter<T>(IQueryable<T> data, ColumnFilterModel filteredColumn,
            ParameterExpression parameterId, MemberExpression propertyToSearch) where T : class
        {
            if (filteredColumn.Filter.Contains("|"))
            {
                Expression<Func<T, bool>> lambda =
                    Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Constant(0), Expression.Constant(1)),
                        parameterId);

                foreach (var filter in filteredColumn.Filter.Split('|'))
                {
                    if (filteredColumn.Type == "equals")
                    {
                        MethodInfo equalsMethod = typeof(string).GetMethod("Equals", new[] { typeof(string) });
                        var expression = Expression.Call(propertyToSearch, equalsMethod, Expression.Constant(filter));
                        lambda = lambda.Or(Expression.Lambda<Func<T, bool>>(expression, parameterId));
                    }
                    else
                    {
                        var expression = Expression.Call(propertyToSearch, "Contains", null,
                            Expression.Constant(filter));
                        lambda = lambda.Or(Expression.Lambda<Func<T, bool>>(expression, parameterId));
                    }
                }

                data = data.Where(lambda);
            }
            else if (filteredColumn.Filter.Contains("??"))
            {
                //search for nulls!
                Expression<Func<T, bool>> lambda =
                    Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Constant(0), Expression.Constant(1)),
                        parameterId);

                MethodInfo equalsMethod = typeof(string).GetMethod("Equals", new[] { typeof(string) });

                var exp = Expression.Equal(propertyToSearch, Expression.Constant(null, propertyToSearch.Type));
                lambda = lambda.Or(Expression.Lambda<Func<T, bool>>(exp, parameterId))
                    .Or(Expression.Lambda<Func<T, bool>>(
                        Expression.Call(propertyToSearch, equalsMethod, Expression.Constant(filteredColumn.Filter)),
                        parameterId));

                data = data.Where(lambda);
            }
            else
            {
                if (filteredColumn.Type == "equals")
                {
                    MethodInfo equalsMethod = typeof(string).GetMethod("Equals", new[] { typeof(string) });
                    data = data.Where(Expression.Lambda<Func<T, bool>>(
                        Expression.Call(propertyToSearch, equalsMethod, Expression.Constant(filteredColumn.Filter)),
                        parameterId));
                }
                else
                {
                    data = data.Where(Expression.Lambda<Func<T, bool>>(
                        Expression.Call(propertyToSearch, "Contains", null, Expression.Constant(filteredColumn.Filter)),
                        parameterId));
                }
            }

            return data;
        }
    }
}
