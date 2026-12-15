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
        SELECT n.R_NATUREDILI_VALEUR AS Nature, n.R_NATUREDILI_LIBELLE_ECRAN AS Libelle, g.NDILGRP_ID_NDILGRP AS IdGroupe, g.NDILGRP_CODE AS CodeGroupe,
               g.NDILGRP_LIBELLE AS Groupe, g.NDILGRP_NUM_ORDRE, ge.NDILGEST_TYPE_GESTION AS Gestion,
               ind.Nb AS NbIndicateurs, i.NDILIND_DATEHEURE, i.NDILIND_NB_DOSSIERS_A_RELANCER, i.NDILIND_NB_DOSSIERS_A_ENJOINDRE,
               i.NDILIND_NB_DOSSIERS_A_RADIER, i.NDILIND_DATE_LAST_RELANCE, i.NDILIND_DATE_LAST_INJONCTION, i.NDILIND_DATE_LAST_RADIATION,
               CASE WHEN LTRIM(RTRIM(sr.Valeur)) IN ('1', 'true', 'True', 'TRUE') THEN 1 ELSE 0 END AS SansRelance,
               CASE WHEN LTRIM(RTRIM(sx.Valeur)) IN ('1', 'true', 'True', 'TRUE') THEN 1 ELSE 0 END AS SansRadiation,
               TRY_CAST(dr.Valeur AS int) AS DelaiRelance, TRY_CAST(di.Valeur AS int) AS DelaiInjonction, TRY_CAST(dx.Valeur AS int) AS DelaiRadiation,
               TRY_CAST(nb.Valeur AS int) AS NbMax
        FROM v2.NATURE_DILIGENCE AS n
        JOIN v2.NATURE_DILIGENCE_GROUPE AS g ON g.NDILGRP_ID_NDILGRP = n.R_NATUREDILI_ID_NDILGRP AND g.NDILGRP_ENABLED = 1
        JOIN v2.NATURE_DILIGENCE_GESTION AS ge ON ge.NDILGEST_ID_NDILGEST = n.R_NATUREDILI_ID_NDILGEST
        OUTER APPLY (SELECT COUNT(*) AS Nb FROM v2.NATURE_DILIGENCE_INDICATEURS AS x WHERE x.NDILIND_NATURE_DILIGENCE = n.R_NATUREDILI_VALEUR) AS ind
        OUTER APPLY (SELECT TOP (1) x.* FROM v2.NATURE_DILIGENCE_INDICATEURS AS x WHERE x.NDILIND_NATURE_DILIGENCE = n.R_NATUREDILI_VALEUR
                     ORDER BY x.NDILIND_ID_NDILIND) AS i
        OUTER APPLY (SELECT TOP (1) p.NADIP_VALEUR_PARAM AS Valeur FROM v2.NATURE_DILIGENCE_PARAM AS p WHERE p.NADIP_NATURE_DILIGENCE = n.R_NATUREDILI_VALEUR
                     AND p.NADIP_CODE_PARAM = 'SansRelance' AND p.NADIP_NUM_ORDRE IS NULL ORDER BY p.NADIP_ID_NADIP) AS sr
        OUTER APPLY (SELECT TOP (1) p.NADIP_VALEUR_PARAM AS Valeur FROM v2.NATURE_DILIGENCE_PARAM AS p WHERE p.NADIP_NATURE_DILIGENCE = n.R_NATUREDILI_VALEUR
                     AND p.NADIP_CODE_PARAM = 'SansRadiation' AND p.NADIP_NUM_ORDRE IS NULL ORDER BY p.NADIP_ID_NADIP) AS sx
        OUTER APPLY (SELECT TOP (1) q.NDILGRPP_VALEUR_PARAM AS Valeur FROM v2.NATURE_DILIGENCE_GROUPE_PARAM AS q
                     WHERE q.NDILGRPP_ID_NDILGRP = g.NDILGRP_ID_NDILGRP AND q.NDILGRPP_CODE_PARAM = 'DelaiDateLastRelance') AS dr
        OUTER APPLY (SELECT TOP (1) q.NDILGRPP_VALEUR_PARAM AS Valeur FROM v2.NATURE_DILIGENCE_GROUPE_PARAM AS q
                     WHERE q.NDILGRPP_ID_NDILGRP = g.NDILGRP_ID_NDILGRP AND q.NDILGRPP_CODE_PARAM = 'DelaiDateLastInjonction') AS di
        OUTER APPLY (SELECT TOP (1) q.NDILGRPP_VALEUR_PARAM AS Valeur FROM v2.NATURE_DILIGENCE_GROUPE_PARAM AS q
                     WHERE q.NDILGRPP_ID_NDILGRP = g.NDILGRP_ID_NDILGRP AND q.NDILGRPP_CODE_PARAM = 'DelaiDateLastRadiation') AS dx
        OUTER APPLY (SELECT TOP (1) q.NDILGRPP_VALEUR_PARAM AS Valeur FROM v2.NATURE_DILIGENCE_GROUPE_PARAM AS q
                     WHERE q.NDILGRPP_ID_NDILGRP = g.NDILGRP_ID_NDILGRP AND q.NDILGRPP_CODE_PARAM = 'NbRelancesMaxARechercher') AS nb
        WHERE n.R_NATUREDILI_UTILISABLE_SAISIE = 1
          AND NOT EXISTS (SELECT 1 FROM v2.NATURE_DILIGENCE_PARAM AS v WHERE v.NADIP_NATURE_DILIGENCE = n.R_NATUREDILI_VALEUR
                          AND v.NADIP_CODE_PARAM = 'VisibleConsole' AND v.NADIP_NUM_ORDRE IS NULL
                          AND LTRIM(RTRIM(v.NADIP_VALEUR_PARAM)) IN ('0', 'false', 'False', 'FALSE'))
        """;

    private const string Requete = $"""
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total FROM ({SurveillancesSql}) AS l
        ORDER BY l.NDILGRP_NUM_ORDRE, l.IdGroupe, l.Nature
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
                morceaux.Add(Nombre("NDILIND_NB_DOSSIERS_A_RELANCER", "à relancer"));
                morceaux.Add(Date("NDILIND_DATE_LAST_RELANCE", "dernière relance", "DelaiRelance", true));
                aTraiter |= Compte("NDILIND_NB_DOSSIERS_A_RELANCER") > 0;
            }
            if (gestion == EcrivainConsoleSurveillances.GestionInjonction)
            {
                morceaux.Add(Nombre("NDILIND_NB_DOSSIERS_A_ENJOINDRE", "à enjoindre"));
                morceaux.Add(Date("NDILIND_DATE_LAST_INJONCTION", "dernière injonction", "DelaiInjonction", codeGroupe != "Greffe"));
                aTraiter |= Compte("NDILIND_NB_DOSSIERS_A_ENJOINDRE") > 0;
            }
            else if (gestion == EcrivainConsoleSurveillances.GestionRelanceRadiation)
            {
                if (sansRelance) morceaux.Add("radiation NC");
                else
                {
                    morceaux.Add(Nombre("NDILIND_NB_DOSSIERS_A_RADIER", "à radier"));
                    morceaux.Add(Date("NDILIND_DATE_LAST_RADIATION", "dernière radiation", "DelaiRadiation", codeGroupe == "Greffe"));
                    aTraiter |= !sansRadiation && Compte("NDILIND_NB_DOSSIERS_A_RADIER") > 0;
                }
            }
            if (FormeLigne.DateDe(r, "NDILIND_DATEHEURE") is { } calcul)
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
