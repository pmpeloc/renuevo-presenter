using System.Drawing;
using RenuevoPresenter.Host.Windows;

namespace RenuevoPresenter.Host.Tests.Windows;

public class PresenterMarkTests
{
    // Identidad de la familia Renuevo (dirección E «Síntesis»): el sello es un cuadrado
    // redondeado con la esquina superior derecha en punta. El splash lo dibuja con GDI+.
    [Fact]
    public void Seal_HasOnlyTheTopRightCornerSharp()
    {
        using var seal = PresenterMark.CreateSeal(new RectangleF(0, 0, 120, 120));

        Assert.True(seal.IsVisible(118.5f, 1.5f), "arriba a la derecha va en punta");
        Assert.False(seal.IsVisible(1.5f, 1.5f), "arriba a la izquierda va redondeada");
        Assert.False(seal.IsVisible(1.5f, 118.5f), "abajo a la izquierda va redondeada");
        Assert.False(seal.IsVisible(118.5f, 118.5f), "abajo a la derecha va redondeada");
        Assert.True(seal.IsVisible(60f, 60f));
    }

    [Fact]
    public void Seal_ScalesToTheGivenBounds()
    {
        using var seal = PresenterMark.CreateSeal(new RectangleF(10, 20, 96, 96));

        var bounds = seal.GetBounds();
        Assert.Equal(10f, bounds.X, 0.5f);
        Assert.Equal(20f, bounds.Y, 0.5f);
        Assert.Equal(96f, bounds.Width, 0.5f);
        Assert.Equal(96f, bounds.Height, 0.5f);
    }
}
