# Genera un pptx de prueba con N diapositivas de texto (requiere PowerPoint).
param([string]$Path, [int]$Slides = 3)
$app = New-Object -ComObject PowerPoint.Application
try {
    $pres = $app.Presentations.Add(0)
    for ($i = 1; $i -le $Slides; $i++) {
        $slide = $pres.Slides.Add($i, 12)
        $box = $slide.Shapes.AddTextbox(1, 60, 60, 600, 120)
        $box.TextFrame.TextRange.Text = "Diapositiva E2E $i"
    }
    $pres.SaveAs($Path)
    $pres.Close()
} finally {
    $app.Quit()
}
