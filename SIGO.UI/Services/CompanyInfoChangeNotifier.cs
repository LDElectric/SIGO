using System;

namespace SIGO.UI.Services
{
    public static class CompanyInfoChangeNotifier
    {
        public static event Action<string?>? CompanyNameSaved;

        public static void NotifyCompanyNameSaved(string? companyName)
        {
            CompanyNameSaved?.Invoke(companyName);
        }
    }
}