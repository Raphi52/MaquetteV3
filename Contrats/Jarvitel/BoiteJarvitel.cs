using System.Text.Json.Serialization;

namespace RigV3.Contrats.Jarvitel;

/// <summary>
/// LA BOITE JARVITEL : le serveur RIG V3 est le point de rencontre entre l'application de l'agent et Autowin
/// (plan-9741df71, lot 1, 19/12/2026 ; mode d'emploi : docs/jarvitel-mains.md, « Le serveur, point de rencontre »).
/// Personne n'appelle Autowin : un relais pose a cote d'Autowin (Outils/Jarvitel/relais.mjs) vient prendre les messages
/// ici et y poste les reponses. Messages et reponses vivent en base commune (soc.EchangeJarvitel, soc.MessageJarvitel,
/// migration SOC-027) : ils survivent au redemarrage du serveur comme du relais.
///
/// Deux familles d'adresses :
///  - celles de l'AGENT portent <c>{greffe}</c> et la politique AgentAdmis : l'agent est celui de la session Windows,
///    il ne lit et ne vise que SES echanges (ceux de son compte, dans ce greffe) ; ceux d'un autre n'existent pas (404) ;
///  - celles du RELAIS portent la cle de service dans <see cref="EnTeteCle"/>, sans session d'agent : 401 sans elle ou
///    avec une autre, 503 tant que le serveur n'en a pas dans sa configuration (routes fermees).
/// </summary>
public static class RoutesBoiteJarvitel
{
    // ---- L'agent (AgentAdmis) ------------------------------------------------------------------------------------

    /// <summary>POST <see cref="DepotJarvitel"/> : depose un message de l'agent. Sans <see cref="DepotJarvitel.Echange"/>,
    /// ouvre un echange ; rend <see cref="DepotJarvitelRecu"/>. 400 texte, session ou capture illisible ; 413 capture de plus
    /// de <see cref="CaptureAuPlus"/> octets ; 404 echange d'un autre ; 409 echange ouvert par une autre session de l'application.</summary>
    public const string Messages = "/socle/{greffe}/boite-jarvitel/messages";

    /// <summary>GET « ?attente=s » : la reponse de Jarvitel a un message de l'agent (<see cref="ReponseBoiteJarvitel"/>).
    /// Attend jusqu'a <see cref="AttenteAuPlus"/> s (defaut) qu'elle arrive, puis rend « pas encore »
    /// (<see cref="ReponseBoiteJarvitel.PasEncore"/>). 404 pour le message d'un autre agent.</summary>
    public const string Reponse = "/socle/{greffe}/boite-jarvitel/messages/{message:long}/reponse";

    /// <summary>GET : Jarvitel est-il joignable (<see cref="EtatRelaisJarvitel"/>) ? Vrai si le relais s'est montre il y a
    /// moins de <see cref="RelaisVuDepuisAuPlus"/>.</summary>
    public const string Joignable = "/socle/{greffe}/boite-jarvitel/joignable";

    // ---- Le relais (cle de service) ------------------------------------------------------------------------------

    /// <summary>GET « ?attente=s » : prend les messages en attente (<see cref="MessagePourRelais"/>[], capture comprise),
    /// au plus <see cref="PriseAuPlus"/> ; attend jusqu'a <see cref="AttenteAuPlus"/> s qu'il en arrive, sinon liste vide.
    /// Un message pris reste au relais <see cref="RepriseApres"/> : sans reponse passe ce delai, il redevient a prendre.</summary>
    public const string RelaisMessages = "/jarvitel/relais/messages";

    /// <summary>PUT <see cref="FilDuRelais"/> : le fil Autowin (« conv-N ») de l'echange. 204 ; 409 si l'echange en a deja
    /// un autre ; 404 echange inconnu.</summary>
    public const string RelaisFil = "/jarvitel/relais/echanges/{echange:long}/fil";

    /// <summary>POST <see cref="ReponseDuRelais"/> : la reponse de Jarvitel au message. 204 ; 409 si le message a deja sa
    /// reponse ; 404 message inconnu (ou qui n'est pas d'un agent).</summary>
    public const string RelaisReponse = "/jarvitel/relais/messages/{message:long}/reponse";

    /// <summary>POST : signe de vie du relais (204). Tout appel admis du relais en vaut un.</summary>
    public const string RelaisVie = "/jarvitel/relais/vie";

    /// <summary>L'en-tete qui porte la cle de service du relais. Jamais dans l'application, un message, un journal ou un commit.</summary>
    public const string EnTeteCle = "X-RigV3-Jarvitel-Cle";

    /// <summary>La variable d'environnement ou le relais et rig.mjs lisent la cle (le serveur, lui, la lit dans sa configuration).</summary>
    public const string VariableCle = "RIGV3_JARVITEL_CLE";

    // ---- Les bornes ----------------------------------------------------------------------------------------------

    /// <summary>Le plus long message compose par l'application (cadre de ChatJarvitel.Composer et phrase de l'agent).</summary>
    public const int TexteAuPlus = 20_000;

    /// <summary>La plus longue reponse postee par le relais (la sortie d'Autowin, lignes du carnet comprises).</summary>
    public const int ReponseAuPlus = 200_000;

    /// <summary>La plus grosse capture (PNG) jointe a un message : 2 Mo.</summary>
    public const int CaptureAuPlus = 2 * 1024 * 1024;

    /// <summary>La session de l'application : 1 a 64 lettres, chiffres, « . », « _ », « : » ou « - ».</summary>
    public const int SessionAuPlus = 64;

    /// <summary>L'attente longue la plus longue, en secondes (lecture de l'agent, prise du relais).</summary>
    public const int AttenteAuPlus = 25;

    /// <summary>Le plus de messages rendus par une prise du relais.</summary>
    public const int PriseAuPlus = 5;

    /// <summary>Un message pris sans reponse depuis ce delai redevient a prendre : le relais qui l'avait est mort.</summary>
    public static readonly TimeSpan RepriseApres = TimeSpan.FromMinutes(15);

    /// <summary>Jarvitel est joignable si le relais s'est montre depuis moins que ce delai.</summary>
    public static readonly TimeSpan RelaisVuDepuisAuPlus = TimeSpan.FromSeconds(60);

    /// <summary>Les 8 premiers octets de tout fichier PNG (RFC 2083, 3.1).</summary>
    public static ReadOnlySpan<byte> SignaturePng => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static string MessagesPour(string greffe) => Messages.Replace("{greffe}", Uri.EscapeDataString(greffe));

    public static string ReponsePour(string greffe, long message, int? attente = null)
        => Reponse.Replace("{greffe}", Uri.EscapeDataString(greffe)).Replace("{message:long}", message.ToString(System.Globalization.CultureInfo.InvariantCulture))
           + (attente is { } s ? "?attente=" + s.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");

    public static string JoignablePour(string greffe) => Joignable.Replace("{greffe}", Uri.EscapeDataString(greffe));

    public static string RelaisMessagesPour(int? attente = null)
        => RelaisMessages + (attente is { } s ? "?attente=" + s.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");

    public static string RelaisFilPour(long echange)
        => RelaisFil.Replace("{echange:long}", echange.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public static string RelaisReponsePour(long message)
        => RelaisReponse.Replace("{message:long}", message.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>La session de l'application est lisible : 1 a <see cref="SessionAuPlus"/> signes parmi lettres ASCII,
    /// chiffres, « . », « _ », « : » et « - ».</summary>
    public static bool SessionLisible(string? session)
        => session is { Length: > 0 and <= SessionAuPlus } && session.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-');

    /// <summary>Le contenu commence par la signature PNG.</summary>
    public static bool EstPng(byte[]? contenu) => contenu is { Length: >= 8 } && contenu.AsSpan(0, 8).SequenceEqual(SignaturePng);
}

/// <summary>Ou en est un message de l'agent : depose, pris par le relais, ou repondu.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<EtatBoiteJarvitel>))]
public enum EtatBoiteJarvitel { Attente, Pris, Repondu }

/// <summary>Un message de l'agent, tel que l'application le depose.</summary>
/// <param name="Echange">L'echange ou il s'inscrit ; null pour en ouvrir un.</param>
/// <param name="Session">La session de l'application qui l'envoie (<see cref="RoutesBoiteJarvitel.SessionLisible"/>). Un echange
/// appartient a la session qui l'a ouvert : celle-la seule y depose (c'est a son application qu'iront les appels d'outils).</param>
/// <param name="Texte">Le message compose par l'application (ChatJarvitel.Composer), 1 a <see cref="RoutesBoiteJarvitel.TexteAuPlus"/> signes.</param>
/// <param name="Capture">Une capture PNG de l'ecran de l'agent, <see cref="RoutesBoiteJarvitel.CaptureAuPlus"/> octets au plus ; facultative.</param>
public sealed record DepotJarvitel(long? Echange, string Session, string Texte, byte[]? Capture = null);

/// <summary>Le message est en base : il attend le relais.</summary>
/// <param name="Joignable">Le relais s'est montre il y a peu (<see cref="EtatRelaisJarvitel.Joignable"/>) ; faux : le message
/// attend quand meme, la barre dit « Jarvitel n'est pas joignable ».</param>
public sealed record DepotJarvitelRecu(long Echange, long Message, bool Joignable);

/// <summary>La reponse de Jarvitel a un message de l'agent, ou « pas encore ».</summary>
/// <param name="Fil">Le fil Autowin de l'echange, des que le relais l'a pose ; null avant.</param>
/// <param name="Texte">La reponse ; null tant qu'elle n'est pas arrivee.</param>
public sealed record ReponseBoiteJarvitel(long Echange, long Message, EtatBoiteJarvitel Etat, string? Fil, string? Texte, DateTimeOffset? RepondueLe)
{
    /// <summary>Vrai tant que la reponse n'est pas arrivee.</summary>
    public bool PasEncore => Texte is null;
}

/// <summary>Jarvitel est-il joignable ? <paramref name="VuLe"/> : le dernier signe du relais connu de ce serveur (null : aucun
/// depuis son demarrage).</summary>
public sealed record EtatRelaisJarvitel(bool Joignable, DateTimeOffset? VuLe);

/// <summary>Un message pris par le relais : ce qu'il faut pour le porter dans le fil Autowin de son echange.</summary>
/// <param name="Fil">Le fil Autowin de l'echange ; null : le relais en ouvre un et le pose (<see cref="RoutesBoiteJarvitel.RelaisFil"/>).</param>
/// <param name="Agent">Le compte Windows de l'agent (tel que la base de son greffe l'enregistre).</param>
/// <param name="Prises">Combien de fois il a ete pris ; plus de 1 : un relais l'avait deja, puis s'est tu.</param>
public sealed record MessagePourRelais(long Message, long Echange, string? Fil, string Agent, string Greffe, string Session,
                                       string Texte, byte[]? Capture, DateTimeOffset DeposeLe, int Prises);

/// <summary>Le fil Autowin d'un echange, pose par le relais (« conv- » et 1 a 12 chiffres, RoutesIdentite.FilJarvitel).</summary>
public sealed record FilDuRelais(string Fil);

/// <summary>La reponse de Jarvitel, postee par le relais (1 a <see cref="RoutesBoiteJarvitel.ReponseAuPlus"/> signes).</summary>
public sealed record ReponseDuRelais(string Texte);
