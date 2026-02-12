using System;

namespace AGGridParameters.Attributes
{
    [AttributeUsage(AttributeTargets.Property)]
    public class ComputedSortAttribute : Attribute
    {
        public readonly string[] PropertiesToSort;

        public ComputedSortAttribute(string[] propertiesToSort)
        {
            PropertiesToSort = propertiesToSort;
        }

    }
}