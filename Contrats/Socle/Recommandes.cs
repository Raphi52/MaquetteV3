namespace RigV3.Contrats.Socle;

// LES LETTRES RECOMMANDEES DU GREFFE (plan « Reconstruction de RIG -- phase 3 », lot 8, 20/12/2026, fil chef conv-892) : TRA-009 saisir une
// lettre recommandee et l'editer sur l'imprime de La Poste, TRA-010 editer le bordereau des recommandes a remettre a La Poste, TRA-011
// enregistrer le retour d'un recommande, TRA-012 traiter un courrier revenu « n'habite pas a l'adresse indiquee » (NPAI). Le serveur :
// Serveur/Socle/Recommandes (ModuleRecommandes.cs) ; l'ecran « Lettres recommandées » (PROC_RECOMMANDES, ecran NEUF de la V3) l'appelle par
// son pont (Pont/EcranRecommandes.cs, web/src/ecrans/EcranRecommandes.tsx). Mode d'emploi : docs/reconstruction/transverse-recommandes.md.
//
// SOURCES V2 (D:\RigApplication\Source) : RIG\DLL\Processus\PROC_JLR (la saisie, OPE_LR / OPE_LRAR ; proc_jlr.md, Detail OPE),
// RIG\DLL\Processus\PROC_BORDLRAR (le bordereau, MetierProcBordlrar.cs), RIG\DLL\Processus\PROC_RETOURLRAR (le retour,
// OPE_RETOURLRAR_RECEPTION.cs), RCS\Exe\PROC_TraitementNpai\FrmProcTraitementNpai.cs (les courriers revenus NPAI).

/// <summary>Les adresses des lettres recommandees, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis ou sans la fonction).</summary>
public static class RoutesRecommandes
{
    /// <summary>GET <c>?jour=aaaa-mm-jj</c> -> <see cref="RecommandesDuGreffe"/> : les lettres recommandees du jour (vide : aujourd'hui), celles
    /// que la saisie a creees et celles qui partent de tout le greffe, avec leur numero, leur imprime et leur retour.</summary>
    public const string Liste = "/socle/greffes/{greffe}/recommandes";

    /// <summary>POST <see cref="SaisieRecommande"/> -> ResultatGeste (RigV3.Contrats.EcransGeneres) dont Editions = les imprimes produits
    /// (422 : le refus de RIG v2, rien d'ecrit, aucun numero consomme). TRA-009 ; fonction <see cref="FonctionSaisir"/>.</summary>
    public const string Saisir = "/socle/greffes/{greffe}/recommandes";

    /// <summary>POST <see cref="DemandeBordereau"/> -> ResultatGeste dont Editions = [le bordereau produit] (422 : rien a editer, ou plus de
    /// 1 000 plis). TRA-010 ; fonction <see cref="FonctionBordereau"/>.</summary>
    public const string Bordereau = "/socle/greffes/{greffe}/recommandes/bordereau";

    /// <summary>POST <see cref="RetourRecommande"/> -> ResultatGeste : le retour ecrit sur chaque pli (422 : le refus de RIG v2). TRA-011 ;
    /// fonction <see cref="FonctionRetour"/>. Les memes regles que l'ecran « Retours LRAR » (PROC_RETOURLRAR) : le meme ecrivain.</summary>
    public const string Retour = "/socle/greffes/{greffe}/recommandes/retour";

    /// <summary>GET -> <see cref="DossierDeLettre"/> : le dossier RCS (n° de gestion ou SIREN) et le destinataire propose (404 : aucun dossier).
    /// POST <see cref="SaisieLettreDossier"/> -> ResultatGeste dont Editions = [l'imprime produit] (422 : le refus de RIG v2, rien d'ecrit). Le processus
    /// LRAR de RIG v2 (lot 7 du plan-9ec7f16d) ; fonction <see cref="FonctionDossier"/>.</summary>
    public const string DossierLu = "/socle/greffes/{greffe}/recommandes/dossier/{numero}", Dossier = "/socle/greffes/{greffe}/recommandes/dossier";

    /// <summary>GET -> <see cref="CourrierRevenu"/> : le courrier revenu dont on saisit le numero de demande ou le numero du recommande
    /// (404 : inconnu). TRA-012 ; fonction <see cref="FonctionNpai"/>.</summary>
    public const string CourrierRevenu = "/socle/greffes/{greffe}/recommandes/npai/{courrier}";

    /// <summary>POST <see cref="TraitementNpai"/> -> ResultatGeste : l'action menee sur le courrier revenu (422 : le refus). TRA-012.</summary>
    public const string Npai = "/socle/greffes/{greffe}/recommandes/npai";

    /// <summary>Les fonctions de RIG v2 (FONCTION de RIG_DEV, lues le 20/12/2026 dans la copie de dev) : « Éditer un LR ou LRAR », « Edition
    /// bordereau LR », « Retour LRAR », « NPAI : Traitement des courriers NPAI ».</summary>
    public const string FonctionSaisir = "JLR", FonctionBordereau = "BORDLR", FonctionRetour = "RETOURLRAR", FonctionNpai = "NPAI", FonctionDossier = "LRAR";

    /// <summary>Les deux sortes de lettre (LRARI_TYPE de LRAR_INFOS) : avec accuse de reception, simple.</summary>
    public const string AvecAccuse = "LRAR", Simple = "LR";

    /// <summary>Le courrier « NPAI » joint a la lettre d'un dossier : celui de RIG v2 (ECOURRIER_2), ou celui des impots (ECOURRIER_3).</summary>
    public const string CourrierNpai = "NPAI", CourrierNpaiImpots = "IMPOTS";

    /// <summary>Les actions sur un courrier revenu que la V3 mene (typeNPAI de RIG v2, getLibelleTypeNpai).</summary>
    public const string ActionEnregistrer = "Enreg", ActionLrarSiege = "SiegeLR";

    /// <summary>Les destinataires d'une saisie au plus (MetierCardinaliteMaximum = 20 de OPE_LR et OPE_LRAR).</summary>
    public const int DestinatairesAuPlus = 20;

    /// <summary>L'adresse <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe), StringComparison.Ordinal);

    /// <summary>L'adresse du dossier <paramref name="numero"/> (n° de gestion ou SIREN) d'une lettre a saisir.</summary>
    public static string DossierPour(string greffe, string numero) => Pour(DossierLu, greffe).Replace("{numero}", Uri.EscapeDataString(numero.Trim()), StringComparison.Ordinal);

    /// <summary>L'adresse du courrier revenu <paramref name="courrier"/> (numero de demande ou de recommande).</summary>
    public static string CourrierRevenuPour(string greffe, string courrier)
        => Pour(CourrierRevenu, greffe).Replace("{courrier}", Uri.EscapeDataString(courrier.Trim()), StringComparison.Ordinal);
}

/// <summary>Un destinataire saisi (une occurrence de OPE_LR ou OPE_LRAR) : sa designation, son adresse (3 lignes au plus, une par ligne) et le
/// nombre de recommandes differents a generer pour lui (vide ou moins de 1 : 1, comme RIG v2).</summary>
public sealed record DestinataireRecommande(string? Designation, string? Adresse, int? Exemplaires);

/// <summary>La saisie de PROC_JLR : la sorte de lettre (<see cref="RoutesRecommandes.AvecAccuse"/> ou <see cref="RoutesRecommandes.Simple"/>)
/// et ses destinataires (1 a <see cref="RoutesRecommandes.DestinatairesAuPlus"/>).</summary>
public sealed record SaisieRecommande(string? Type, DestinataireRecommande[]? Destinataires);

/// <summary>L'adresse d'une lettre, telle que RIG v2 la saisit (<paramref name="TypeVoie"/> : son code, R, AV, BD...).</summary>
public sealed record AdresseLettre(string Numero, string TypeVoie, string Voie, string Complement, string CodePostal, string Commune);

/// <summary>Un dossier RCS et le destinataire que RIG v2 propose : la denomination d'une societe, ou la civilite, le nom et le prenom d'une personne ; l'adresse de son
/// siege ou de son etablissement (null : aucune) ; la premiere reference (le n° de gestion) ; <paramref name="Avertissement"/> : le dossier est radie.</summary>
public sealed record DossierDeLettre(int IdDossier, string Numero, string Civilite, string Nom, string Prenom, string Denomination, AdresseLettre? Adresse, string Reference1, string? Avertissement);

/// <summary>La lettre recommandee d'un dossier : le dossier, la sorte de lettre, le destinataire corrige par l'agent, ses trois references (15 caracteres) et le
/// courrier NPAI a joindre (<see cref="RoutesRecommandes.CourrierNpai"/>, <see cref="RoutesRecommandes.CourrierNpaiImpots"/> ou vide).</summary>
public sealed record SaisieLettreDossier(string? Dossier, string? Type, string? Civilite, string? Nom, string? Prenom, string? Denomination, string? Complement, AdresseLettre? Adresse,
                                         string? Reference1, string? Reference2, string? Reference3, string? CourrierNpai);

/// <summary>Une lettre recommandee du greffe : son edition (DMNED_ID_DMNED), son numero (DMNED_NUM_LRAR, « 2C 034 739 9041 0 » imprime), sa
/// sorte, son destinataire, la demande qui l'a creee (numero et processus), sa creation, sa phase d'edition en mots, si son imprime est
/// produit, et son retour (le libelle de PARAM_LRAR_INFOS et la date ; null sans retour).</summary>
public sealed record LettreRecommandee(int IdEdition, string Numero, string Type, string Destinataire, string Adresse, string Demande, string Processus,
                                       DateTime? Creee, string Phase, bool Produite, string? Retour, DateTime? DateRetour);

/// <summary>Les lettres recommandees du jour <paramref name="Jour"/> ; <paramref name="PlageLrCommandee"/> faux : la saisie d'une lettre simple
/// est fermee (« Impossible vous n'avez pas commandé de plage de LR »).</summary>
public sealed record RecommandesDuGreffe(DateTime Jour, LettreRecommandee[] Lettres, bool PlageLrCommandee);

/// <summary>Le bordereau a editer : le jour de depot (vide : aujourd'hui) et, facultatif, les plis coches (DMNED_ID_DMNED) -- vide : tous les
/// plis avec accuse de reception du jour (la grille de PROC_BORDLRAR, tout coche par defaut).</summary>
public sealed record DemandeBordereau(DateOnly? Jour, int[]? Plis);

/// <summary>Le retour de plis (la section « Retour » de PROC_RETOURLRAR) : leurs numeros (le code-barre scanne), la modalite (« Réception »
/// par defaut, « NPAI », « Non réclamé », « Pli non envoyé », « Refusé », « Incomplet »), la date, ou la case « Date non renseignée ».</summary>
public sealed record RetourRecommande(string[]? Numeros, string? Modalite, DateOnly? Date, bool SansDate);

/// <summary>Un courrier revenu (le « flash » de FrmProcTraitementNpai) : sa demande, la formalite telle que RIG v2 l'affiche, le dossier RCS
/// et l'adresse de son siege, le traitement deja fait (null : aucun), les actions que la V3 propose (<see cref="RoutesRecommandes.ActionEnregistrer"/>,
/// <see cref="RoutesRecommandes.ActionLrarSiege"/>) et, sans action, pourquoi.</summary>
public sealed record CourrierRevenu(int IdDemande, string NumeroDemande, string Formalite, string? Dossier, string? Siege, string? DejaTraite,
                                    string[] Actions, string? SansAction);

/// <summary>L'action menee sur le courrier revenu <paramref name="Courrier"/> (numero de demande ou de recommande).</summary>
public sealed record TraitementNpai(string? Courrier, string? Action);
