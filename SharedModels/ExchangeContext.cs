using System;
using System.Collections.Generic;

namespace SharedModels
{
    public static class ExchangeContext
    {
        public static Action ImportExchangeAction;

        public static List<ElementData> Elements =
            new List<ElementData>();

        public static void Clear()
        {
            Elements.Clear();
        }
    }
}