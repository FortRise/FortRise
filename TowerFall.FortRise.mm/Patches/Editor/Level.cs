using System;
using System.Xml;
using Monocle;
using MonoMod;

namespace TowerFall.Editor;

public class patch_Level : Level
{
    public TilesLayer TilesLayer
    {
        [MonoModIgnore]
        get => throw new NotImplementedException();
        [MonoModIgnore]
        private set => throw new NotImplementedException();
    }

    public TilesLayer BGTilesLayer;
    public TilesLayer SolidTilesLayer;
    private TilesLayer xmlActiveTilesLayer;

    public patch_Level() : base() {}

    public patch_Level(XmlElement xml) : base(xml) {}

    public bool EditingSolidTiles => TilesLayer == SolidTilesLayer;

    public void SetSolidTilesMode(bool solid)
    {
        TilesLayer = solid ? SolidTilesLayer : BGTilesLayer;
    }

    internal void SetActiveTilesLayer(TilesLayer layer)
    {
        TilesLayer = layer;
    }

    [Postfix("System.Void .ctor()")]
    private void ctor_Postfix()
    {
        BGTilesLayer = TilesLayer;
        SolidTilesLayer = new TilesLayer(this);
    }

    [Postfix("System.Void .ctor(System.Xml.XmlElement)")]
    private void ctorXml_Postfix(XmlElement xml)
    {
        BGTilesLayer = TilesLayer;
        SolidTilesLayer = xml["SolidTiles"] is { } solidTiles
            ? new TilesLayer(this, solidTiles)
            : new TilesLayer(this);
    }

    [Prefix(nameof(ToXML))]
    private void ToXML_Prefix()
    {
        xmlActiveTilesLayer = TilesLayer;
        TilesLayer = BGTilesLayer;
    }

    [Postfix(nameof(ToXML))]
    private static void ToXML_Postfix(patch_Level __instance, XmlDocument doc, XmlElement __result)
    {
        __instance.TilesLayer = __instance.xmlActiveTilesLayer;
        __instance.xmlActiveTilesLayer = null;

        var data = __instance.SolidTilesLayer.TileData;
        foreach (int tile in data)
        {
            if (tile != -1)
            {
                XmlElement solidTiles = doc.CreateElement("SolidTiles");
                solidTiles.InnerText = Calc.IntGridToCSV(data);
                __result.AppendChild(solidTiles);
                return;
            }
        }
    }
}
