namespace RigV3.Contrats.Socle;

// LE REGISTRE CHRONOLOGIQUE CERTIFIE ET LES LETTRES A FACTURER (lot 16 du plan « Reconstruction de RIG -- phase 3 », plan-78e3a1ea,
// 21/12/2026 : SED-018 certifier le registre chronologique sans laisser de trou entre deux editions, SED-017 garder les lettres de
// reclamation et de refus a facturer jusqu'a leur facture ; mode d'emploi : docs/reconstruction/editions-chronologique.md). Le serveur les
// publie (Serveur/Socle/Chronologique/ModuleChronologique.cs).
//
// SOURCES V2 (D:\RigApplication\Source) : le processus REGR « Edition - Registres du RCS » (PROCVB6), ses ULT du registre chronologique
// certifie VB6\Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_SURV\ULT_1CCREGCHRO.cls (la periode proposee), ULT_GCREG_OK.cls (le compte),
// ULT_R9CREG.cls (la certification : « ne pas mettre de trou dans le registreAuthentique »), ULT_TITCERTREG.cls (le titre) ; la table
// REGISTRE_AUTHENTIQUE (BaseDeDonnees\RigDatabase\dbo\Tables) ; la signature du registre RCS\Exe\Signature (CertSign, Oodrive). Les lettres
// a facturer : Outils\DLL\RigMetier\ActionRcs\ReclamationRefusAFacturer.cs, _Dossier\DossierRCS.cs:327-345 et :1754-1763, la purge
// Outils\DLL\RigArchivage\Menage\Demande.cs:133-137.

/// <summary>Les adresses du registre chronologique du RCS, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis ou sans
/// la fonction <see cref="Fonction"/>).</summary>
public static class RoutesRegistreChronologique
{
    /// <summary>GET -> <see cref="EtatRegistreChronologique"/> : le dernier registre certifie, d'ou partira le suivant, les formalites qui
    /// l'attendent. Lecture : l'agent admis.</summary>
    public const string Etat = "/socle/greffes/{greffe}/registre-chronologique";

    /// <summary>POST <see cref="EditionRegistreChronologique"/> -> ResultatGeste (RigV3.Contrats.EcransGeneres) dont Editions = [le registre
    /// produit par le moteur commun des documents] et Ids = [numero du registre, id de l'edition] (422 : le refus, rien d'ecrit, aucun
    /// numero consomme). Fonction <see cref="Fonction"/>.</summary>
    public const string Editions = "/socle/greffes/{greffe}/registre-chronologique/editions";

    /// <summary>GET -> <see cref="ControleRegistreChronologique"/> : la suite des registres certifies verifiee (signatures, continuite,
    /// formalites, documents). Fonction <see cref="Fonction"/>.</summary>
    public const string Controle = "/socle/greffes/{greffe}/registre-chronologique/controle";

    /// <summary>La fonction de RIG v2 du processus des registres du RCS (PROCESSUS_ET_FONCTIONALITE « REGR », « Edition - Registres du
    /// RCS », lue dans RIG_DEV le 21/12/2026).</summary>
    public const string Fonction = "REGR";

    /// <summary>La serie de numeros des registres certifies (NUM-013 : « RGCH », format aaaa/nnnn) et celle des numeros chronologiques des
    /// formalites du registre (« RC1 » : DossierRCS.TypeNumeroMetier, hors I1, I2 et AC).</summary>
    public const string SerieRegistre = "RGCH", SerieChrono = "RC1";

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe), StringComparison.Ordinal);
}

/// <summary>
/// Editer le registre chronologique jusqu'au jour <see cref="Au"/> inclus (le « Date fin » de RIG v2, aujourd'hui au plus).
/// <see cref="Brouillon"/> : le registre « non certifie » de RIG v2 -- imprime, sans numero, sans rattacher les formalites ni signer, ses
/// trous nommes au document ; sinon le registre est certifie.
/// </summary>
public sealed record EditionRegistreChronologique(DateOnly Au, bool Brouillon = false);

/// <summary>Un registre certifie : son rang dans la suite, son numero (RGCH), sa periode exacte (du = la fin du precedent), ses premier et
/// dernier numeros chronologiques, ses formalites (dont rattrapees : datees avant sa periode, oubliees du precedent), les numeros manquants
/// declares (NUM-013) qu'il nomme, son edition, son document et l'empreinte SHA-256 du PDF, sa signature.</summary>
public sealed record RegistreCertifie(int Rang, string Numero, DateTime Du, DateTime Au, string? Premier, string? Dernier, int Formalites,
    int Rattrapees, int Manquants, int IdEdition, string Document, string EmpreintePdf, string Signature, DateTime CertifieLe, string CertifiePar);

/// <summary>
/// L'etat du registre : le dernier registre certifie par la V3 (null : aucun encore), sinon le dernier de RIG v2 dont la V3 prend la suite
/// (<see cref="SuiteDeRigV2"/>) ; le debut exact du prochain registre (null : aucun registre avant, il partira de la plus ancienne
/// formalite) ; les formalites non certifiees et la plus ancienne.
/// </summary>
public sealed record EtatRegistreChronologique(RegistreCertifie? Dernier, string? SuiteDeRigV2, DateTime? ProchainDu, int EnAttente,
    DateTime? PlusAncienne);

/// <summary>Un defaut trouve par le controle : sa nature (ALTERE, RUPTURE, TROU, HORS_REGISTRE, DOCUMENT), le registre et le detail.</summary>
public sealed record DefautRegistre(string Nature, string? Registre, string Detail);

/// <summary>Le controle de la suite des registres certifies : combien sont verifies, les defauts (aucun : la suite est intacte et sans
/// trou).</summary>
public sealed record ControleRegistreChronologique(int Registres, int Formalites, DefautRegistre[] Defauts)
{
    /// <summary>Vrai si aucun defaut.</summary>
    public bool Intact => Defauts.Length == 0;
}

/// <summary>Les adresses des lettres de reclamation et de refus a facturer (SED-017), dans la base V3 du greffe <c>{greffe}</c>.</summary>
public static class RoutesLettresAFacturer
{
    /// <summary>GET ?dossier=&lt;numero de gestion&gt;&amp;toutes=true -> <see cref="LettreAFacturer"/>[] : les lettres encore a facturer
    /// (toutes=true : aussi les facturees), les plus anciennes d'abord. Lecture : l'agent admis.</summary>
    public const string Liste = "/socle/greffes/{greffe}/lettres-a-facturer";

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe), StringComparison.Ordinal);
}

/// <summary>
/// Une lettre de reclamation ou de refus a facturer (v2.RECLAMATION_REFUS_A_FACTURER) : son id, sa nature (« réclamation » : etat N,
/// « refus » : etat O), son mode d'envoi (LS lettre simple, LRAR, D dematerialise, MAIL), sa date, la procedure et la demande qui l'ont
/// faite (numero, etat), son dossier (numero de gestion) ou son non-inscrit, sa facture (null : encore a facturer).
/// </summary>
public sealed record LettreAFacturer(int Id, string Nature, string ModeEnvoi, DateTime Date, string? Procedure, string? Demande,
    string? EtatDemande, string? Dossier, int? NonInscrit, string? Facture);
