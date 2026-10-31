using System.Text.RegularExpressions;

namespace AuscultaVR.Study
{
    /// <summary>
    /// Pseudonymous codes such as P001. The strict format keeps a typed name out of the logs.
    /// The list linking codes to people is kept outside this project.
    /// </summary>
    public static class ParticipantCode
    {
        static readonly Regex Format = new Regex(@"^P[0-9]{3}$", RegexOptions.CultureInvariant);

        public static bool IsValid(string code) => code != null && Format.IsMatch(code);
    }
}
