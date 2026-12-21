using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Console des surveillances » (PROC_SURV) : une ligne par surveillance du greffe, dans son groupe, avec les indicateurs du calcul de
/// nuit. Les actions par lot : EcrivainConsoleSurveillances.cs. Lot 14 du plan-0b5d53ce (04/12/2026, conv-2360).
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\SURVEILLANCES\PROC_SURV. PROC_SURV.DoInitObject (PROC_SURV.cs:27-35) charge les groupes actifs
/// (NATURE_DILIGENCE_GROUPE, NDILGRP_ENABLED, ordre NDILGRP_NUM_ORDRE) et les indicateurs (NATURE_DILIGENCE_INDICATEURS, ecrits par le
/// calcul de nuit) ; OPE_SURVEILLANCES.DoChargerDonnees (:28-89) range dans chaque groupe ses natures de diligence
/// (R_NATUREDILI_ID_NDILGRP) visibles dans la console (NatureDiligence.IsVisibleConsole, NatureDiligence.cs:79-88 : le parametre
/// VisibleConsole de NATURE_DILIGENCE_PARAM, vrai s'il manque, ET R_NATUREDILI_UTILISABLE_SAISIE) ; _AddSurveillance (:154-228) en
/// montre le type, le libelle, et :
///   - « Nb dossiers a relancer » et « Date derniere relance », sauf pour une nature SansRelance (parametre de NATURE_DILIGENCE_PARAM :
///     « NC », Non concerne) ;
///   - pour une gestion a injonction (NATURE_DILIGENCE_GESTION INJ) « Nb dossiers a enjoindre » et « Date derniere injonction » ; pour
///     relance et radiation (RELROF) « Nb dossiers a radier » et « Date derniere radiation », « NC » pour une nature sans relance ;
///   - aucun ou plusieurs indicateurs pour la nature : « < Erreur > » dans ses six cellules, le message « Une erreur est survenue durant
///     la recuperation de la valeur de l'indicateur. » en info-bulle (OPE_SURVEILLANCES._SetIndicateursError, :93-106) -- la ligne le dit
///     (« indicateurs : < Erreur > (...) ») et son etat est « En erreur » (Rejetee), aucune marche faite : RIG v2 n'en dit aucun nombre, la
///     V3 ne la dit donc pas « A jour » (lot 43 du plan-0b5d53ce : l'ecart du lot 14). La ligne RESTE COCHABLE, comme dans RIG v2, dont
///     les boutons de la ligne restent actifs (seule « Relance » se verrouille, sans relance : OPE_SURVEILLANCES.cs:170-178) : dans
///     RIG_DEV, les huit surveillances du greffe (S123-xxx, relance et radiation d'office) ont leurs indicateurs en erreur, et leur
///     radiation d'office ne se lance que d'ici. Une LigneLue.Erreur (lot 1 : « une ligne lue en erreur, aucun geste », FormeFile.tsx)
///     les aurait bloquees.
///     Un indicateur vide : « < ! > » (« La donnee n'a pas pu etre trouvee. », :130-133).
/// LE ROUGE DES DATES (SurveillancesDataGridView._RowPrePaintDateIndicateur, :399-428, delais de ConsoleSurveillances.DelaiIndicateur) :
/// une date de derniere relance, d'injonction (President, Juge commis) ou de radiation (Greffe) plus vieille que le delai du groupe
/// (NATURE_DILIGENCE_GROUPE_PARAM DelaiDateLastRelance, DelaiDateLastInjonction, DelaiDateLastRadiation ; 90 jours dans RIG_DEV ; absent
/// ou < 1 : pas de couleur) s'ecrit en rouge : la ligne dit « delai depasse » apres cette date. La ligne reste cochable (une alerte, pas
/// une saisie a corriger : la relancer est justement le geste).
/// ETAT : des dossiers a relancer (nature avec relance), a enjoindre (INJ) ou a radier (RELROF) -> A traiter ; aucun -> A jour ; indicateurs
/// en erreur -> En erreur (<see cref="EtatEnErreur"/>).
/// Id = le type de la nature (R_NATUREDILI_VALEUR), que l'ecrivain relit.
/// NON REPRIS (nomme) : la colonne « Regles metier » (une boite de dialogue de texte) et la source des donnees (Infogreffe ou Amitel, une
/// image) ; le badge « Derniere mise a jour faite le » du groupe est dans chaque ligne (« calcul du … »).
/// </summary>
internal sealed class LecteurConsoleSurveillances : ILecteurEcran
{
    public string Procedure => "PROC_SURV";

    /// <summary>Les surveillances de la console (en tete), la nature, sa gestion, son groupe et ses parametres ; @nature : une seule (l'ecrivain).</summary>
    internal const string SurveillancesSql = """
        SELECT n.Code AS Nature, n.LibelleEcran AS Libelle, g.Id AS IdGroupe, g.Code AS CodeGroupe,
               g.Libelle AS Groupe, g.NumeroOrdre, ge.TypeGestion AS Gestion,
               ind.Nb AS NbIndicateurs, i.DateHeure, i.NombreARelancer, i.NombreAEnjoindre,
               i.NombreARadier, i.DerniereRelanceLe, i.DerniereInjonctionLe, i.DerniereRadiationLe,
               CASE WHEN LTRIM(RTRIM(sr.Valeur)) IN ('1', 'true', 'True', 'TRUE') THEN 1 ELSE 0 END AS SansRelance,
               CASE WHEN LTRIM(RTRIM(sx.Valeur)) IN ('1', 'true', 'True', 'TRUE') THEN 1 ELSE 0 END AS SansRadiation,
               TRY_CAST(dr.Valeur AS int) AS DelaiRelance, TRY_CAST(di.Valeur AS int) AS DelaiInjonction, TRY_CAST(dx.Valeur AS int) AS DelaiRadiation,
               TRY_CAST(nb.Valeur AS int) AS NbMax
        FROM rcs.NatureDiligence AS n
        JOIN rcs.GroupeDiligence AS g ON g.Id = n.IdGroupeDiligence AND g.EstActif = 1
        JOIN rcs.GestionDiligence AS ge ON ge.Id = n.IdGestionDiligence
        OUTER APPLY (SELECT COUNT(*) AS Nb FROM rcs.IndicateurNatureDiligence AS x WHERE x.NatureDiligence = n.Code) AS ind
        OUTER APPLY (SELECT TOP (1) x.* FROM rcs.IndicateurNatureDiligence AS x WHERE x.NatureDiligence = n.Code
                     ORDER BY x.Id) AS i
        OUTER APPLY (SELECT TOP (1) p.Valeur AS Valeur FROM rcs.ParametreNatureDiligence AS p WHERE p.NatureDiligence = n.Code
                     AND p.CodeParametre = 'SansRelance' AND p.NumeroOrdre IS NULL ORDER BY p.Id) AS sr
        OUTER APPLY (SELECT TOP (1) p.Valeur AS Valeur FROM rcs.ParametreNatureDiligence AS p WHERE p.NatureDiligence = n.Code
                     AND p.CodeParametre = 'SansRadiation' AND p.NumeroOrdre IS NULL ORDER BY p.Id) AS sx
        OUTER APPLY (SELECT TOP (1) q.Valeur AS Valeur FROM rcs.ParametreGroupeDiligence AS q
                     WHERE q.IdGroupeDiligence = g.Id AND q.CodeParametre = 'DelaiDateLastRelance') AS dr
        OUTER APPLY (SELECT TOP (1) q.Valeur AS Valeur FROM rcs.ParametreGroupeDiligence AS q
                     WHERE q.IdGroupeDiligence = g.Id AND q.CodeParametre = 'DelaiDateLastInjonction') AS di
        OUTER APPLY (SELECT TOP (1) q.Valeur AS Valeur FROM rcs.ParametreGroupeDiligence AS q
                     WHERE q.IdGroupeDiligence = g.Id AND q.CodeParametre = 'DelaiDateLastRadiation') AS dx
        OUTER APPLY (SELECT TOP (1) q.Valeur AS Valeur FROM rcs.ParametreGroupeDiligence AS q
                     WHERE q.IdGroupeDiligence = g.Id AND q.CodeParametre = 'NbRelancesMaxARechercher') AS nb
        WHERE n.EstUtilisableEnSaisie = 1
          AND NOT EXISTS (SELECT 1 FROM rcs.ParametreNatureDiligence AS v WHERE v.NatureDiligence = n.Code
                          AND v.CodeParametre = 'VisibleConsole' AND v.NumeroOrdre IS NULL
                          AND LTRIM(RTRIM(v.Valeur)) IN ('0', 'false', 'False', 'FALSE'))
        """;

    private const string Requete = $"""
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total FROM ({SurveillancesSql}) AS l
        ORDER BY l.NumeroOrdre, l.IdGroupe, l.Nature
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, r => Ligne(r, aujourdhui), ct, new SqlParameter("@plafond", plafond));

    /// <summary>Le groupe d'un code de groupe (ConsoleSurveillances.DelaiIndicateur : President, JugeCommis, Greffe).</summary>
    private static LigneLue Ligne(SqlDataReader r, DateTime aujourdhui)
    {
        var nature = FormeLigne.Texte(r, "Nature");
        var gestion = FormeLigne.Texte(r, "Gestion");
        var codeGroupe = FormeLigne.Texte(r, "CodeGroupe");
        var sansRelance = Convert.ToInt32(r["SansRelance"], CultureInfo.InvariantCulture) == 1;
        var sansRadiation = Convert.ToInt32(r["SansRadiation"], CultureInfo.InvariantCulture) == 1;
        var nbIndicateurs = Convert.ToInt32(r["NbIndicateurs"], CultureInfo.InvariantCulture);
        string? Nombre(string colonne, string libelle) => r[colonne] is DBNull ? $"{libelle} < ! >" : $"{libelle} {Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture)}";
        int Compte(string colonne) => r[colonne] is DBNull ? 0 : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
        string? Date(string colonne, string libelle, string delai, bool colore)
        {
            if (FormeLigne.DateDe(r, colonne) is not { } d) return null;
            var depasse = colore && r[delai] is int jours && jours >= 1 && (aujourdhui - d).TotalDays > jours;
            return $"{libelle} le {FormeLigne.Date(d)}" + (depasse ? ", délai dépassé" : "");
        }
        var morceaux = new List<string?>();
        var aTraiter = false;
        var enErreur = false;
        if (nbIndicateurs != 1)
        {
            morceaux.Add("indicateurs : < Erreur > (une erreur est survenue durant la récupération de la valeur de l'indicateur)");
            enErreur = true;
        }
        else
        {
            if (sansRelance) morceaux.Add("relance NC");
            else
            {
                morceaux.Add(Nombre("NombreARelancer", "à relancer"));
                morceaux.Add(Date("DerniereRelanceLe", "dernière relance", "DelaiRelance", true));
                aTraiter |= Compte("NombreARelancer") > 0;
            }
            if (gestion == EcrivainConsoleSurveillances.GestionInjonction)
            {
                morceaux.Add(Nombre("NombreAEnjoindre", "à enjoindre"));
                morceaux.Add(Date("DerniereInjonctionLe", "dernière injonction", "DelaiInjonction", codeGroupe != "Greffe"));
                aTraiter |= Compte("NombreAEnjoindre") > 0;
            }
            else if (gestion == EcrivainConsoleSurveillances.GestionRelanceRadiation)
            {
                if (sansRelance) morceaux.Add("radiation NC");
                else
                {
                    morceaux.Add(Nombre("NombreARadier", "à radier"));
                    morceaux.Add(Date("DerniereRadiationLe", "dernière radiation", "DelaiRadiation", codeGroupe == "Greffe"));
                    aTraiter |= !sansRadiation && Compte("NombreARadier") > 0;
                }
            }
            if (FormeLigne.DateDe(r, "DateHeure") is { } calcul)
                morceaux.Add($"calcul du {FormeLigne.Date(calcul)} {calcul.ToString("HH:mm", CultureInfo.InvariantCulture)}");
        }
        var etat = enErreur ? EtatEnErreur : aTraiter ? "AFaire" : "Validee";
        return new LigneLue(FormeLigne.Joindre(nature, FormeLigne.Texte(r, "Libelle")), FormeLigne.Joindre([.. morceaux]), FormeLigne.Texte(r, "Groupe"),
                            etat, etat == "Validee" ? [0] : [])
        { Id = nature };
    }

    /// <summary>L'etat d'une surveillance aux indicateurs en erreur (« En erreur » du descripteur, Pont/EcransGeneres/Surveillances.cs).</summary>
    internal const string EtatEnErreur = "Rejetee";

}
