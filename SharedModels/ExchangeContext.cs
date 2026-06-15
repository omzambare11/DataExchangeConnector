using System.Collections.Generic;

namespace SharedModels
{
    public static class ExchangeContext
    {
        public static List<ElementData> Elements
            = new List<ElementData>();

        public static void Clear()
        {
            Elements = new List<ElementData>();
        }
    }
}