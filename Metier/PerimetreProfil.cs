using System;
using System.Collections.Generic;
using System.Linq;

namespace RigV3Desktop;

/// <summary>
/// QUI VOIT QUOI. Un agent du greffe ne pratique qu'un metier a la fois :
/// le RCS, le judiciaire, ou l'endettement (injonctions de payer et
/// creances). Le menu de gauche porte pourtant le catalogue ENTIER de
/// RIG v2 : sans filtre, chacun traverse cent cinquante ecrans dont neuf
/// sur dix ne le concernent pas.
///
/// Ce tableau dit, pour les ecrans PROPRES a un metier, quels domaines y
/// ont acces. Un code ABSENT du tableau est TRANSVERSE : tout le monde le
/// voit (le courrier, la GED, la comptabilite, les reglages). La regle par
/// defaut est donc « visible » : ajouter un ecran au menu ne le fait jamais
/// disparaitre par accident.
/// </summary>
public static class PerimetreProfil
{
    private static readonly string[] Rcs = [DomaineGed.Rcs];
    private static readonly string[] Jud = [DomaineGed.Judiciaire];
    private static readonly string[] JudEnd = [DomaineGed.Judiciaire, DomaineGed.Endettement];
    private static readonly string[] RcsEnd = [DomaineGed.Rcs, DomaineGed.Endettement];
    private static readonly string[] RcsJud = [DomaineGed.Rcs, DomaineGed.Judiciaire];

    /// <summary>Les ecrans reserves, par code de procedure.</summary>
    private static readonly Dictionary<string, string[]> ParProc = new(StringComparer.Ordinal)
    {
        // ---- Registre du commerce ----
        ["PROC_DAS"] = Rcs, ["PROC_DASBEN"] = Rcs,
        ["OUVERTURE_DOSSIER"] = Rcs, ["PROC_VDOSSIER"] = Rcs,
        ["PROC_VCHIFFRES"] = Rcs, ["PROC_REJETS_BILANS"] = Rcs,
        ["PROC_BE"] = Rcs, ["PROC_BEN"] = Rcs, ["PROC_DBEN_ALERT"] = Rcs,
        ["PROC_MMA"] = RcsEnd, ["PROC_MDIL"] = Rcs, ["PROC_XEX"] = Rcs,
        // Les RELANCES et INJONCTIONS sont du recouvrement : l'endettement les
        // suit avec le RCS (demande utilisateur du 2026-09-17).
        ["PROC_DCA_RELANCE"] = RcsEnd, ["PROC_DCA_INJ"] = RcsEnd,
        ["PROC_DBE_RELANCE"] = RcsEnd, ["PROC_DBE_INJ"] = RcsEnd,
        ["PROC_SRBE_RAPPEL"] = RcsEnd,
        // Actes retenus et actes rejetes : ouverts aussi a l'endettement
        // (demande utilisateur du 2026-09-17).
        ["PROC_ACTRET"] = RcsEnd, ["PROC_ACTREJ"] = RcsEnd,
        // Commandes web (NeoRIG) : etats d'endettement ET certificats du
        // registre ; l'endettement les traite avec le RCS, comme les relances.
        ["PROC_COMMANDES_WEB"] = RcsEnd,

        // ---- Judiciaire ----
        ["PROC_XAFF"] = Jud, ["PROC_NPC"] = Jud, ["PROC_CJUD"] = Jud,
        ["PROC_MESIN"] = Jud,
        ["PROC_DEPOTJUD"] = Jud, ["PROC_DEP"] = Jud, ["PROC_DEPPCM"] = Jud,
        ["PROC_VJUD"] = Jud,
        ["PROC_ACTEUR_JUD"] = Jud,
        ["PROC_OPE"] = Jud, // lot 2 du plan-9ec7f16d (22/12/2026)
        ["PROC_MJUD"] = Jud, ["PROC_MPC"] = Jud, ["PROC_CHM"] = Jud, // CHM : refait au lot 8 du plan-72560f4a (19/12/2026)
        ["PROC_GESTAUDS"] = Jud, ["PROC_COMPO"] = Jud,
        ["PROC_PREAUD"] = Jud, ["PROC_GCONV"] = Jud, ["PROC_MPCS"] = Jud,
        ["PROC_AUDIENCE"] = Jud, ["PROC_RETAUD"] = Jud, ["PROC_LISTE_DELIBERES"] = Jud,
        ["PROC_REDA"] = Jud, ["PROC_REDA_MASSE"] = Jud,
        ["PROC_DEST_REDA"] = Jud, ["PROC_SIGNJUD"] = Jud,
        ["PROC_ORDOSIGN"] = Jud, ["PROC_IMPLEG"] = Jud, // IMPLEG : idem
        ["PROC_GEDJUD"] = Jud, ["PROC_SDEMATJUD"] = Jud,

        // ---- Endettement : injonctions de payer, creances, recouvrement.
        // Partagees avec le judiciaire, qui instruit les memes affaires.
        ["PROC_IPE"] = JudEnd, ["PROC_SURVIP"] = JudEnd, ["PROC_IPSUIVI"] = JudEnd,
        ["PROC_CREANCE"] = JudEnd,
        ["PROC_MODCREANCE"] = JudEnd, ["PROC_INTEGCREANCE"] = JudEnd,

        // ---- REGLAGES AVANCES : fermes a l'endettement (demande utilisateur
        // du 2026-09-17). Le verbe « Mon poste » (accueil, dates, aide) reste
        // ouvert a tous : ce sont les referentiels et les outils qui sortent.
        ["PROC_GESTEMAIL"] = RcsJud,
        ["PROC_REQUETES"] = RcsJud,

        // ---- Les fonctions de RIG v2 retrouvees le 24/11/2026 (conv-2142,
        // Pont/EcransGeneres/FonctionsRetrouvees.cs) : le metier de l'ecran qui
        // les reunit, ou celui de leurs voisines.
        ["PROC_DCA"] = Rcs,
        ["PROC_ACTREJ_CMD_WEB"] = RcsEnd,
    };

    /// <summary>Cet ecran est-il dans le perimetre de ces domaines ? Un ecran
    /// non reserve l'est toujours.</summary>
    public static bool Visible(string code, string[] domaines)
        => !ParProc.TryGetValue(code, out var requis)
           || requis.Any(domaines.Contains);

    /// <summary>Les domaines qui voient cet ecran, vide s'il est transverse.
    /// Sert aux bancs de controle.</summary>
    public static string[] Reserve(string code)
        => ParProc.TryGetValue(code, out var r) ? r : [];
}
