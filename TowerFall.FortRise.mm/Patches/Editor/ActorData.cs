using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;

namespace TowerFall.Editor;

public class patch_ActorData : ActorData 
{
    public extern static void orig_Init();
    public Dictionary<string, string> Attributes;
    public Dictionary<string, string[]> AttributeSchemas;
    public static Dictionary<string, patch_ActorData> Data;
    public static List<patch_ActorData> ActorDatas;

    public Func<Actor, Vector2, bool> Validate;
    public int MaxNodes;

    public static void Init() 
    {
        if (Data != null)
        {
            return;
        }

        ActorDatas = [];

        orig_Init();
        PatchVanillaActor();

        AddActorDataModded(new() 
        {
            Name = "Dummy",
            Title = "DUMMY",
            Subtexture = TFGame.Atlas["dummy/dummy"],
            TextureSizeRect = new Vector2(12, 20),
            Width = 12,
            Height = 20,
            AllowScreenWrap = true,
            Origin = new Vector2(1, -10),
            Attributes = new()
            {
                { "Facing", "Left" }
            },
            AttributeSchemas = new()
            {
                { "Facing", ["Left", "Right"]}
            },
            Renderer = DrawDummy
        });

        AddActorDataModded(new() 
        {
            Name = "Orb",
            Title = "ORB ALT",
            Subtexture = TFGame.EditorAtlas["actors/orb"],
            Width = 14,
            Height = 14,
            AllowScreenWrap = true,
            Origin = Vector2.Zero,
            Renderer = (actor, at, alpha) => 
            {
                Draw.TextureCentered(TFGame.Atlas["details/orbHolder"], at + new Vector2(0, 12), Color.White * alpha);
                Draw.TextureCentered(actor.Data.Subtexture, at, Color.White * alpha);
            }
        });

        AddActorDataModded(new() 
        {
            Name = "FloorMiasma",
            Title = "FLOOR MIASMA",
            Subtexture = TFGame.Atlas["quest/floorMiasma"],
            Width = 10,
            Height = 10,
            AllowScreenWrap = true,
            TextureSizeRect = new Vector2(10, 10),
            ResizeableX = true,
            Attributes = new() {
                { "Group", "0" }
            },
            Renderer = (actor, at, alpha) => 
            {
                Subtexture subtexture = TFGame.Atlas["quest/floorMiasma"];
                Vector2 pos = at + new Vector2(-actor.Width / 2, -actor.Height / 2);
                Draw.Texture(subtexture, new Rectangle(0, 0, 10, 10), pos, Color.White * alpha);
                Draw.Texture(subtexture, new Rectangle(20, 0, 10, 10), pos + Vector2.UnitX * (actor.Width - 10), Color.White * alpha);

                for (int i = 0; i < actor.Width / 10 - 2; i++)
                {
                    Draw.Texture(subtexture, new Rectangle(10, 0, 10, 10), pos + Vector2.UnitX * (10 + i * 10), Color.White * alpha);
                }
            }
        });

        AddActorDataModded(new() 
        {
            Name = "Cobwebs",
            Title = "COBWEB",
            Subtexture = TFGame.Atlas["details/cobwebs"],
            TextureSizeRect = new Vector2(20, 20),
            Width = 20,
            Height = 20,
            AllowScreenWrap = true,
            Origin = new Vector2(0, 0),
            Validate = (actor, at) => 
            {
                bool west = actor.Level.SolidsLayer.Check(at + new Vector2(-11f, 0f));
                bool east = actor.Level.SolidsLayer.Check(at + new Vector2(11f, 0f));
                bool north = actor.Level.SolidsLayer.Check(at + new Vector2(0f, -11f));
                bool south = actor.Level.SolidsLayer.Check(at + new Vector2(0f, 11f));

                if (north && west) { return true; }
                if (north && east) { return true; }
                if (south && west) { return true; }
                if (south && east) { return true; }

                return false;
            },
            Renderer = (actor, at, alpha) => 
            {
                bool west = actor.Level.SolidsLayer.Check(at + new Vector2(-11f, 0f));
                bool east = actor.Level.SolidsLayer.Check(at + new Vector2(11f, 0f));
                bool north = actor.Level.SolidsLayer.Check(at + new Vector2(0f, -11f));
                bool south = actor.Level.SolidsLayer.Check(at + new Vector2(0f, 11f));

                SpriteEffects spriteEffects;
                Subtexture subtexture = TFGame.Atlas["details/cobwebs"];
                Rectangle rectangle = new Rectangle(
                    subtexture.X, subtexture.Y, 20, 20
                );

                int invalidY = rectangle.Y + 40;

                Vector2 newAt = at;

                if (north && west)
                {
                    spriteEffects = SpriteEffects.None;
                }
                else if (north && east)
                {
                    spriteEffects = SpriteEffects.FlipHorizontally;
                }

                else if (south && west)
                {
                    rectangle.Y += 20;
                    spriteEffects = SpriteEffects.None;
                }
                else 
                {
                    if (!south || !east)
                    {
                        rectangle.Y += 40;
                        spriteEffects = SpriteEffects.None;
                    }
                    else 
                    {
                        rectangle.Y += 20;
                        spriteEffects = SpriteEffects.FlipHorizontally;
                    }
                }

                newAt.X -= 10;
                newAt.Y -= 10;

                Draw.SpriteBatch.Draw(
                    subtexture.Texture2D, 
                    new Rectangle((int)newAt.X, (int)newAt.Y, 20, 20),
                    rectangle,
                    invalidY == rectangle.Y ? Color.Red : Color.White * alpha,
                    0f,
                    Vector2.One,
                    spriteEffects,
                    1f
                );
            }
        });

        AddActorDataModded(new() 
        {
            Name = "BGCrystal",
            Title = "CRYSTAL",
            Subtexture = TFGame.EditorAtlas["actors/MoonstoneCrystal"],
            Width = 10,
            Height = 10,
            AllowScreenWrap = true,
            Origin = new Vector2(0f, -5f)
        });

        AddActorDataModded(new() 
        {
            Name = "RainDrops",
            Title = "RAINDROPS",
            Subtexture = TFGame.Atlas["details/rainDrops"],
            Width = 10,
            Height = 10,
            AllowScreenWrap = true,
            TextureSizeRect = new Vector2(10, 10),
            ResizeableX = true,
            Origin = new Vector2(0, -5),
            Renderer = (actor, at, alpha) => 
            {
                Subtexture subtexture = TFGame.Atlas["details/rainDrops"];
                Vector2 pos = at + new Vector2(-actor.Width / 2, -actor.Height / 2);
                Draw.Texture(subtexture, new Rectangle(0, 0, 10, 10), pos, Color.White * alpha);
                Draw.Texture(subtexture, new Rectangle(20, 0, 10, 10), pos + Vector2.UnitX * (actor.Width - 10), Color.White * alpha);

                for (int i = 0; i < actor.Width / 10 - 2; i++)
                {
                    Draw.Texture(subtexture, new Rectangle(10, 0, 10, 10), pos + Vector2.UnitX * (10 + i * 10), Color.White * alpha);
                }
            }
        });

        AddActorDataModded(new() 
        {
            Name = "GhostShipWindow",
            Title = "SHIP WINDOW",
            Subtexture = TFGame.Atlas["details/shipWindow"],
            Width = 20,
            Height = 20,
            AllowScreenWrap = true,
            TextureSizeRect = new Vector2(20, 20),
            DarkWorldDLC = true
        });

        AddActorDataModded(new() 
        {
            Name = "SnowClump",
            Title = "SNOW CLUMP",
            Subtexture = TFGame.Atlas["details/snowDeposit"],
            Width = 10,
            Height = 10,
            TextureSizeRect = new Vector2(10, 10),
            AllowScreenWrap = true,
            Origin = new Vector2(-5, 5)
        });

        AddActorDataModded(new() 
        {
            Name = "BGMushroom",
            Title = "MUSHROOM",
            Subtexture = TFGame.Atlas["details/wallMushroom"],
            Width = 10,
            Height = 10,
            TextureSizeRect = new Vector2(10, 10),
            AllowScreenWrap = true,
            Origin = new Vector2(0, -5)
        });

        AddActorDataModded(new() 
        {
            Name = "BGBigMushroom",
            Title = "BIG MUSHROOM",
            Subtexture = TFGame.Atlas["details/bigMushroom"],
            Width = 10,
            Height = 20,
            AllowScreenWrap = true,
            Origin = new Vector2(0, 10)
        });

        AddActorDataModded(new() 
        {
            Name = "KingIntro",
            Title = "KING'S THRONE",
            Subtexture = TFGame.Atlas["throneRoom"],
            Width = 20,
            Height = 35,
            TextureSizeRect = new Vector2(20, 35),
            AllowScreenWrap = true,
            Origin = new Vector2(0, 5)
        });

        AddActorDataModded(new() 
        {
            Name = "FakeWall",
            Title = "FAKE WALL",
            Subtexture = TFGame.EditorAtlas["actors/movingTiles"],
            Width = 20,
            Height = 20,
            MinWidth = 10,
            MinHeight = 10,
            ResizeableX = true,
            ResizeableY = true,
            Renderer = DrawFakeWall
        });

        AddActorDataModded(new() 
        {
            Name = "PrismBlock",
            Title = "PRISM BLOCK",
            Subtexture = TFGame.BossAtlas["cataclysm/block2x3"],
            Width = 20,
            Height = 30,
            AllowScreenWrap = true,
            TextureSizeRect = new Vector2(20, 20),
            HasNodes = true,
            ResizeableX = true,
            ResizeableY = true,
            MinWidth = 20,
            MinHeight = 10,
            NodeCount = 1,
            Validate = (actor, at) => 
            {
                return (actor.Width == 40 && actor.Height == 10) ||
                    (actor.Width == 20 && actor.Height == 30) ||
                    (actor.Width == 30 && actor.Height == 10);
            },
            Renderer = (actor, at, alpha) => 
            {
                Subtexture subtexture;
                if (actor.Width == 40 && actor.Height == 10)
                {
                    subtexture = TFGame.BossAtlas["cataclysm/block4x1"];
                }
                else if (actor.Width == 20 && actor.Height == 30)
                {
                    subtexture = TFGame.BossAtlas["cataclysm/block2x3"];
                }
                else if (actor.Width == 30 && actor.Height == 10)
                {
                    subtexture = TFGame.BossAtlas["cataclysm/block3x1"];
                }
                else 
                {
                    Draw.Rect(at.X - actor.Width * 0.5f, at.Y - actor.Height * 0.5f, actor.Width, actor.Height, Color.Red * alpha);
                    return;
                }

                Draw.TextureCentered(subtexture, at, Color.White * alpha);
            }
        });

        AddActorDataModded(new()
        {
            Name = "LoopPlatform",
            Title = "LOOP",
            Subtexture = TFGame.EditorAtlas["actors/ghostPlatform"],
            Origin = new Vector2(-10f, -5f),
            Width = 20,
            Height = 10,
            AllowScreenWrap = true,
            ResizeableX = true,
            MinWidth = 20,
            MaxWidth = 320,
            Weight = 3,
            DarkWorldDLC = true,
            Attributes = new()
            {
                { "Direction", "Right" }
            },
            AttributeSchemas = new()
            {
                { "Direction", ["Left", "Right", "Up", "Down"] }
            },
            Renderer = DrawLoopPlatform
        });

        AddActorDataModded(new()
        {
            Name = "RotatePlatformsCenter",
            Title = "ROTATE",
            Subtexture = TFGame.EditorAtlas["actors/ghostPlatform"],
            Width = 10,
            Height = 10,
            Weight = 3,
            DarkWorldDLC = true,
            Attributes = new()
            {
                { "Amount", "3" },
                { "Radius", "45" },
                { "Width", "40" },
                { "DegSpeed", "0.6" }
            },
            Renderer = DrawRotatePlatformsCenter
        });
    }

    private static void DrawGhostTiles(Vector2 topLeft, int width, float alpha)
    {
        Subtexture subtexture = TFGame.Atlas["loopPlatformTiles"];
        Color color = Color.White * alpha;
        Draw.Texture(subtexture, new Rectangle(0, 0, 10, 10), topLeft, color);
        Draw.Texture(subtexture, new Rectangle(20, 0, 10, 10), topLeft + Vector2.UnitX * (width - 10), color);
        for (int i = 0; i < width / 10 - 2; i++)
        {
            Draw.Texture(subtexture, new Rectangle(10, 0, 10, 10), topLeft + Vector2.UnitX * (10 + i * 10), color);
        }
    }

    private static void DrawLoopPlatform(Actor actor, Vector2 at, float alpha)
    {
        DrawGhostTiles(at + new Vector2(-actor.Width / 2, -8f), actor.Width, alpha);

        var attributes = ((patch_Actor)actor).Attributes;
        string direction = attributes is not null && attributes.TryGetValue("Direction", out var d) ? d : "Right";
        Vector2 dir = direction switch
        {
            "Left" => -Vector2.UnitX,
            "Up" => -Vector2.UnitY,
            "Down" => Vector2.UnitY,
            _ => Vector2.UnitX
        };

        Vector2 tip = at + dir * 6f;
        Vector2 side = new Vector2(-dir.Y, dir.X) * 3f;
        Color color = Color.Yellow * alpha;
        Draw.Line(at - dir * 6f, tip, color);
        Draw.Line(tip, tip - dir * 3f + side, color);
        Draw.Line(tip, tip - dir * 3f - side, color);
    }

    private static void DrawRotatePlatformsCenter(Actor actor, Vector2 at, float alpha)
    {
        var attributes = ((patch_Actor)actor).Attributes;
        int amount = GetIntAttribute(attributes, "Amount", 3);
        int radius = GetIntAttribute(attributes, "Radius", 45);
        int width = GetIntAttribute(attributes, "Width", 40);

        if (amount > 0)
        {
            float step = MathHelper.TwoPi / amount;
            for (int i = 0; i < amount; i++)
            {
                Vector2 platform = at + Calc.AngleToVector(-MathHelper.PiOver2 + i * step, radius) + Vector2.UnitX * (-width / 2);
                DrawGhostTiles(platform + new Vector2(0f, -3f), width, alpha * 0.6f);
            }
        }

        Color color = Color.Yellow * alpha;
        Draw.Line(at - Vector2.UnitX * 4f, at + Vector2.UnitX * 4f, color);
        Draw.Line(at - Vector2.UnitY * 4f, at + Vector2.UnitY * 4f, color);
    }

    private static int GetIntAttribute(Dictionary<string, string> attributes, string key, int fallback)
    {
        if (attributes is not null && attributes.TryGetValue(key, out var value) && int.TryParse(value, out int result))
        {
            return result;
        }
        return fallback;
    }

    private static void DrawDummy(Actor actor, Vector2 at, float alpha)
    {
        var attributes = ((patch_Actor)actor).Attributes;
        float facing = attributes is not null && attributes.TryGetValue("Facing", out var f) && f == "Right" ? 1f : -1f;
        Vector2 position = actor.ExportPosition;
        int frame = 0;

        var dummyHitbox = new Rectangle((int)position.X - 4, (int)position.Y - 8, 8, 18);
        if (FindChain(actor, dummyHitbox, out var chainTop, out int chainHeight))
        {
            if (CheckSolids(actor.Level.SolidsLayer, dummyHitbox))
            {
                chainTop.Y += 5;
            }
            position = chainTop + new Vector2(0, chainHeight - 6);
            frame = 1;
        }
        position += at - actor.Position;

        Subtexture body = TFGame.Atlas["dummy/dummy"];
        Subtexture head = TFGame.Atlas["dummy/head"];
        var bodyClip = new Rectangle(body.X + frame * 12, body.Y, 12, 20);
        var bodyPos = position + new Vector2(facing < 0 ? 1 : 0, 0);
        var headPos = position + new Vector2(0, 5);
        var bodyOrigin = new Vector2(7, 0);
        var headOrigin = new Vector2(3, 4);
        var scale = new Vector2(facing, 1f);

        Color outline = Color.Black * alpha;
        for (int i = -1; i < 2; i += 1)
        {
            for (int j = -1; j < 2; j += 1)
            {
                if (i == 0 && j == 0)
                {
                    continue;
                }
                var offset = new Vector2(i, j);
                Draw.SpriteBatch.Draw(head.Texture2D, headPos + offset, head.Rect, outline, 0f, headOrigin, scale, SpriteEffects.None, 0f);
                Draw.SpriteBatch.Draw(body.Texture2D, bodyPos + offset, bodyClip, outline, 0f, bodyOrigin, scale, SpriteEffects.None, 0f);
            }
        }

        Color color = Color.White * alpha;
        Draw.SpriteBatch.Draw(body.Texture2D, bodyPos, bodyClip, color, 0f, bodyOrigin, scale, SpriteEffects.None, 0f);
        Draw.SpriteBatch.Draw(head.Texture2D, headPos, head.Rect, color, 0f, headOrigin, scale, SpriteEffects.None, 0f);
    }

    private static void DrawFakeWall(Actor actor, Vector2 at, float alpha)
    {
        Vector2 topLeft = at - new Vector2(actor.Width / 2, actor.Height / 2);
        Vector2 exportPosition = actor.ExportPosition;
        bool aligned = exportPosition.X % 10 == 0 && exportPosition.Y % 10 == 0;

        var scene = Engine.Instance.Scene;
        var editor = scene as EditorScene ?? (scene as OverlayScene)?.Editor;
        var tileset = (editor?.SolidsLayerUI as patch_SolidsLayerUI)?.Tileset;
        if (tileset is not null && actor.Level?.SolidsLayer is { } solids)
        {
            int cellX = (int)(exportPosition.X / 10f);
            int cellY = (int)(exportPosition.Y / 10f);
            int cellWidth = actor.Width / 10;
            int cellHeight = actor.Height / 10;

            bool[,] bits = (bool[,])solids.BitData.Clone();
            for (int i = cellX; i < cellX + cellWidth; i += 1)
            {
                for (int j = cellY; j < cellY + cellHeight; j += 1)
                {
                    if (i >= 0 && i < 32 && j >= 0 && j < 24)
                    {
                        bits[i, j] = true;
                    }
                }
            }

            Calc.PushRandom(actor.Level.LoadSeed);
            int[,] tiles = Tiler.Tile(bits, tileset.AutotileData, null, 10, 10, Tiler.EdgeBehavior.Wrap);
            Calc.PopRandom();

            Subtexture texture = tileset.Texture;
            int tilesPerRow = texture.Width / 10;
            int tileCount = tilesPerRow * (texture.Height / 10);
            for (int i = 0; i < cellWidth; i += 1)
            {
                for (int j = 0; j < cellHeight; j += 1)
                {
                    int x = cellX + i;
                    int y = cellY + j;
                    if (x < 0 || x >= 32 || y < 0 || y >= 24)
                    {
                        continue;
                    }

                    int tile = tiles[x, y];
                    if (tile < 0 || tile >= tileCount)
                    {
                        continue;
                    }

                    var clip = new Rectangle(tile % tilesPerRow * 10, tile / tilesPerRow * 10, 10, 10);
                    Draw.Texture(texture, clip, topLeft + new Vector2(i * 10, j * 10), Color.White * alpha);
                }
            }
        }

        Draw.HollowRect(topLeft.X, topLeft.Y, actor.Width, actor.Height, (aligned ? Color.White * 0.5f : Color.Red) * alpha);
    }

    private static void DrawLantern(Actor actor, Vector2 at, float alpha)
    {
        Vector2 position = actor.ExportPosition;
        var hitbox = new Rectangle((int)position.X - 3, (int)position.Y - 10, 6, 10);
        if (!FindChain(actor, hitbox, out var chainTop, out int chainHeight))
        {
            Draw.TextureCentered(actor.Data.Subtexture, at, Color.White * alpha);
            return;
        }

        position = chainTop + new Vector2(0, chainHeight) + (at - actor.Position);
        Subtexture lantern = TFGame.Atlas["lantern"];
        var clip = new Rectangle(lantern.X, lantern.Y, 10, 10);
        Draw.SpriteBatch.Draw(lantern.Texture2D, position, clip, Color.White * alpha, 0f, new Vector2(5, 0), Vector2.One, SpriteEffects.None, 0f);
    }

    private static bool FindChain(Actor actor, Rectangle hitbox, out Vector2 chainTop, out int chainHeight)
    {
        chainTop = Vector2.Zero;
        chainHeight = 0;
        if (actor.Level?.ActorsLayer is null)
        {
            return false;
        }

        foreach (var chain in actor.Level.ActorsLayer.Actors)
        {
            if (chain.Data.Name != "Chain")
            {
                continue;
            }

            Vector2 top = chain.ExportPosition;
            if (hitbox.Intersects(new Rectangle((int)top.X - 4, (int)top.Y, 8, chain.Height)))
            {
                chainTop = top;
                chainHeight = chain.Height;
                return true;
            }
        }

        return false;
    }

    private static bool CheckSolids(SolidsLayer solids, Rectangle rect)
    {
        if (solids is null)
        {
            return false;
        }

        for (int x = (int)MathF.Floor(rect.Left / 10f); x <= (int)MathF.Floor((rect.Right - 1) / 10f); x += 1)
        {
            for (int y = (int)MathF.Floor(rect.Top / 10f); y <= (int)MathF.Floor((rect.Bottom - 1) / 10f); y += 1)
            {
                if (solids.Check(new Vector2(x * 10, y * 10)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void PatchVanillaActor()
    {
        if (Data is null)
        {
            return;
        }

        if (Data.TryGetValue("Lantern", out var lantern))
        {
            lantern.Renderer = DrawLantern;
        }

        foreach (var name in (string[])["MovingPlatform", "ShiftBlock"])
        {
            if (Data.TryGetValue(name, out var single))
            {
                single.MaxNodes = 1;
            }
        }

        if (Data.TryGetValue("Spawner", out var spawner))
        {
            spawner.HasNode = true;
            spawner.Attributes = [];
            spawner.Attributes.Add("name", "---");
        }

        var treasureChest = Data["TreasureChest"];
        treasureChest.Attributes = [];
        treasureChest.Attributes.Add("Type", "Normal");
        treasureChest.Attributes.Add("Mode", "Normal");
        treasureChest.Attributes.Add("Treasure", "Arrows");
        treasureChest.AttributeSchemas = [];

        treasureChest.AttributeSchemas.Add("Type", ["Normal", "AutoOpen", "Special", "Bottomless"]);
        treasureChest.AttributeSchemas.Add("Mode", ["Normal", "Enemies", "Touch", "Torches", "Event", "Time"]);
    }

    private static ActorData AddActorDataModded(ActorDataConstruct construct)
    {
        Subtexture subtexture = construct.Subtexture;
        if (construct.TextureSizeRect is {} rect)
        {
            var x = construct.Subtexture.X;
            var y = construct.Subtexture.Y;

            var tex = construct.Subtexture.Texture;
            subtexture = new Subtexture(tex, x, y, (int)rect.X, (int)rect.Y);
        }

        patch_ActorData actorData = new patch_ActorData
        {
            Name = construct.Name,
            Title = construct.Title,
            Subtexture = subtexture,
            Origin = construct.Origin,
            DefaultWidth = construct.Width,
            DefaultHeight = construct.Height,
            AllowScreenWrap = construct.AllowScreenWrap,
            HasNode = construct.HasNodes,
            ResizeableX = construct.ResizeableX,
            ResizeableY = construct.ResizeableY,
            MinWidth = construct.MinWidth == 0 ? construct.Width : construct.MinWidth,
            MaxWidth = construct.MaxWidth,
            MinHeight = construct.MinHeight == 0 ? construct.Height : construct.MinHeight,
            MaxHeight = construct.MaxHeight,
            Weight = construct.Weight,
            DarkWorldDLC = construct.DarkWorldDLC,
            Renderer = construct.Renderer,
            Validate = construct.Validate,
            Attributes = construct.Attributes,
            AttributeSchemas = construct.AttributeSchemas,
            MaxNodes = construct.NodeCount > 0 ? construct.NodeCount : 0
        };

        Data.Add(construct.Name, actorData);
        ActorDatas.Add(actorData);
        return actorData;
    }


    private extern static patch_ActorData orig_AddData(string name, string title, Subtexture subtexture, Vector2 origin, int width, int height, bool allowScreenWrap, bool hasNode, bool resizeableX, bool resizeableY, int minWidth, int maxWidth, int minHeight, int maxHeight, int weight, bool darkWorldDLC, Action<Actor, Vector2, float> renderer = null);

    private static patch_ActorData AddData(string name, string title, Subtexture subtexture, Vector2 origin, int width, int height, bool allowScreenWrap, bool hasNode, bool resizeableX, bool resizeableY, int minWidth, int maxWidth, int minHeight, int maxHeight, int weight, bool darkWorldDLC, Action<Actor, Vector2, float> renderer = null) 
    {
        var data = orig_AddData(name, title, subtexture, origin, width, height, allowScreenWrap, hasNode, resizeableX, resizeableY, minWidth, maxWidth, minHeight, maxHeight, weight, darkWorldDLC, renderer);

        ActorDatas.Add(data);
        return data;
    }

    private struct ActorDataConstruct 
    {
        public required string Name;
        public required string Title;
        public required Subtexture Subtexture;
        public Vector2? TextureSizeRect;
        public Vector2 Origin;
        public int Width;
        public int Height;

        public bool AllowScreenWrap;
        public bool HasNodes;
        public bool ResizeableX;
        public bool ResizeableY;
        public int NodeCount = -1;
        public int MinWidth;
        public int MinHeight;
        public int MaxWidth = 320;
        public int MaxHeight = 240;
        public int Weight = 1;
        public bool DarkWorldDLC;
        public Action<Actor, Vector2, float> Renderer;
        public Func<Actor, Vector2, bool> Validate;
        public Dictionary<string, string> Attributes;
        public Dictionary<string, string[]> AttributeSchemas;

        public ActorDataConstruct() {}
    }
}
