using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Monocle;
using TowerFall;

namespace FortRise;

internal sealed class UIDownloadProgress : Entity
{
    public delegate Task Work(UIDownloadProgress progress, CancellationToken token);

    private const float BarWidth = 160f;
    private const float BarHeight = 8f;

    private readonly string title;
    private readonly Work work;
    private readonly Action<Task, bool> onFinished;
    private readonly CancellationTokenSource cancellation = new();
    private long downloaded;
    private long total = -1;
    private string label;
    private Task task;

    public string Label
    {
        get => Volatile.Read(ref label);
        set => Volatile.Write(ref label, value);
    }

    public UIDownloadProgress(string title, Work work, Action<Task, bool> onFinished) : base(new Vector2(160f, 120f), 0)
    {
        this.title = title.ToUpperInvariant();
        this.work = work;
        this.onFinished = onFinished;
        Depth = -10000;
    }

    public void Report(long copied, long length)
    {
        Interlocked.Exchange(ref downloaded, copied);
        Interlocked.Exchange(ref total, length);
    }

    public override void Added()
    {
        base.Added();
        task = Task.Run(() => work(this, cancellation.Token));
    }

    public override void Update()
    {
        base.Update();
        MenuInput.Update();

        if (!task.IsCompleted)
        {
            if (MenuInput.Back)
            {
                cancellation.Cancel();
            }
            return;
        }

        RemoveSelf();
        onFinished(task, cancellation.IsCancellationRequested);
    }

    public override void Removed()
    {
        base.Removed();
        cancellation.Dispose();
    }

    public override void Render()
    {
        Draw.Rect(0, 0, 320, 240, Color.Black * 0.7f);
        MenuPanel.DrawPanel(X - 100f, Y - 30f, 200f, 60f);

        Draw.OutlineTextCentered(TFGame.Font, title, Position + new Vector2(0f, -38f), Color.White, 2f);

        if (Label is not null)
        {
            Draw.TextCentered(TFGame.Font, Label.ToUpperInvariant(), Position + new Vector2(0f, -16f), Color.White);
        }

        long copied = Interlocked.Read(ref downloaded);
        long length = Interlocked.Read(ref total);
        float progress = length > 0 ? Math.Clamp((float)copied / length, 0f, 1f) : 0f;

        var barPosition = Position + new Vector2(-BarWidth / 2f, -BarHeight / 2f);
        Draw.Rect(barPosition.X - 1, barPosition.Y - 1, BarWidth + 2, BarHeight + 2, Color.White);
        Draw.Rect(barPosition.X, barPosition.Y, BarWidth, BarHeight, Color.Black);
        Draw.Rect(barPosition.X, barPosition.Y, BarWidth * progress, BarHeight, Calc.HexToColor("F87858"));

        string status = length > 0
            ? $"{copied / 1048576f:0.0} / {length / 1048576f:0.0} MB  ({progress * 100f:0}%)"
            : $"{copied / 1048576f:0.0} MB";
        Draw.TextCentered(TFGame.Font, status, Position + new Vector2(0f, 14f), Color.White);
        Draw.TextCentered(TFGame.Font, "BACK TO CANCEL", Position + new Vector2(0f, 24f), Color.Gray);
    }
}
