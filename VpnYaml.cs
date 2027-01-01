using System.Text.Json;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Zapret;

internal static class VpnYaml
{
    // Только данные, без привязки YAML к типам .NET, внешних ссылок и разворачивания псевдонимов.
    internal static string ToJson(string text)
    {
        try
        {
            var parser=new Parser(new StringReader(text));
            int remaining=60000;
            object Read(int depth)
            {
                if (--remaining<0 || depth>32) throw new InvalidDataException("Слишком сложная структура YAML.");
                if (parser.TryConsume<Scalar>(out var value)) return value.Value;
                if (parser.TryConsume<SequenceStart>(out _))
                {
                    var items=new List<object>();
                    while (!parser.TryConsume<SequenceEnd>(out _)) items.Add(Read(depth+1));
                    return items;
                }
                if (parser.TryConsume<MappingStart>(out _))
                {
                    var map=new Dictionary<string,object>();
                    while (!parser.TryConsume<MappingEnd>(out _))
                    {
                        var key=parser.Consume<Scalar>().Value;
                        if (!map.TryAdd(key,Read(depth+1))) throw new InvalidDataException("Повторяющийся ключ YAML.");
                    }
                    return map;
                }
                throw new InvalidDataException("Подписка YAML содержит неподдерживаемые ссылки или теги.");
            }
            parser.Consume<StreamStart>();
            parser.Consume<DocumentStart>();
            var result=Read(0);
            parser.Consume<DocumentEnd>();
            parser.Consume<StreamEnd>();
            return JsonSerializer.Serialize(result);
        }
        catch(YamlException) { throw new InvalidDataException("Не удалось прочитать YAML. Проверьте раздел proxies."); }
    }
}
