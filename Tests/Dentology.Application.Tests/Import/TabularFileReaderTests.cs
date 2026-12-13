using System.Text;
using Dentology.Infrastructure.Import;

namespace Dentology.Application.Tests.Import;

public class TabularFileReaderTests
{
    private readonly TabularFileReader _reader = new();

    private TabularFile Csv(string text, Encoding? encoding = null)
        => _reader.Read(new MemoryStream((encoding ?? Encoding.UTF8).GetBytes(text)), "pacientes.csv", 100);

    [Fact]
    public void Csv_WithSemicolons_AsSpanishExcelSavesIt()
    {
        var file = Csv("Nombre;Apellido;Teléfono\r\nCamila;Vargas;809-555-0101\r\n\r\nLuis;Peña;8295550102\r\n");

        Assert.Equal(["Nombre", "Apellido", "Teléfono"], file.Headers);
        Assert.Equal(2, file.Rows.Count);
        Assert.Equal(["Luis", "Peña", "8295550102"], file.Rows[1].Cells);
        Assert.Equal(4, file.Rows[1].Line);
    }

    [Fact]
    public void Csv_QuotedCells_KeepCommasQuotesAndLineBreaks()
    {
        var file = Csv("nombre,direccion\n\"Ana\",\"Calle 5, \"\"Los Prados\"\"\nSanto Domingo\"\n");

        Assert.Equal("Calle 5, \"Los Prados\"\nSanto Domingo", file.Rows[0].Cells[1]);
    }

    [Fact]
    public void Csv_InWindows1252_IsDecoded()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var file = Csv("Nombre;Apellido\nJosé;Núñez\n", Encoding.GetEncoding(1252));

        Assert.Equal(["José", "Núñez"], file.Rows[0].Cells);
    }

    [Fact]
    public void Csv_WithBom_HasACleanFirstHeader()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Nombre,Apellido\nAna,Gil\n")).ToArray();

        var file = _reader.Read(new MemoryStream(bytes), "p.csv", 10);

        Assert.Equal("Nombre", file.Headers[0]);
    }

    [Fact]
    public void Xlsx_ReadsText_Numbers_AndDates()
    {
        var bytes = MinimalXlsx.Create(
        [
            ["Nombre", "Cédula", "Fecha de nacimiento", "Teléfono"],
            ["Camila", 1234567890L, new DateOnly(1992, 3, 14), 8095550101L],
        ]);

        var file = _reader.Read(new MemoryStream(bytes), "Pacientes.XLSX", 10);

        Assert.Equal(["Nombre", "Cédula", "Fecha de nacimiento", "Teléfono"], file.Headers);
        Assert.Equal(["Camila", "1234567890", "1992-03-14", "8095550101"], file.Rows[0].Cells);
    }

    [Theory]
    [InlineData("pacientes.pdf", TabularFileProblem.UnsupportedType)]
    [InlineData("pacientes.xlsx", TabularFileProblem.Unreadable)]
    public void AFileThatIsNotASpreadsheet_IsRefused(string fileName, TabularFileProblem problem)
    {
        var error = Assert.Throws<TabularFileException>(() => _reader.Read(new MemoryStream("hola"u8.ToArray()), fileName, 10));

        Assert.Equal(problem, error.Problem);
    }

    [Fact]
    public void OnlyHeaders_IsAnEmptyFile()
        => Assert.Equal(TabularFileProblem.Empty, Assert.Throws<TabularFileException>(() => Csv("Nombre;Apellido\n;\n")).Problem);

    [Fact]
    public void TooManyRows_AreRefused()
    {
        var text = "Nombre\n" + string.Concat(Enumerable.Range(1, 101).Select(i => $"P{i}\n"));

        Assert.Equal(TabularFileProblem.TooManyRows, Assert.Throws<TabularFileException>(() => Csv(text)).Problem);
    }
}
