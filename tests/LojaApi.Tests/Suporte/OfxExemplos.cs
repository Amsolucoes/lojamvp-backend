namespace LojaApi.Tests.Suporte;

// Arquivos OFX de exemplo (fictícios) da pasta Suporte/Ofx, copiados para a saída dos testes.
public static class OfxExemplos
{
    public const string SgmlLatin1 = "extrato-sgml-latin1.ofx";
    public const string XmlUtf8 = "extrato-xml-utf8.ofx";
    public const string ComFuso = "extrato-com-fuso.ofx";
    public const string VirgulaDecimal = "extrato-virgula-decimal.ofx";
    public const string Quebrado = "extrato-quebrado.ofx";
    public const string NaoEOfx = "nao-e-ofx.ofx";

    public static byte[] Bytes(string nome) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Ofx", nome));
}
