using System.Text.RegularExpressions;

namespace SIGO.Core.Helpers
{
    public static class TagHelper
    {
        public static string GetTagName(string description)
        {
            if (string.IsNullOrWhiteSpace(description)) return string.Empty;
            // Simple replace spaces with underscores, matched to previous simple logic but centralized.
            // If the InputPage used complex logic, we would replicate it here.
            // Based on InputPage inspection, it seems to use the Item Name directly or with simple modifications.
            // Let's assume the "Item Name" from the Excel IS the description.
            
            // Current simple logic observed in ImportPage: desc.Replace(" ", "_")
            return description.Trim().Replace(" ", "_").ToUpper();
        }
    }
}
