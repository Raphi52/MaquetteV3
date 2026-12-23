namespace RigV3Desktop.Pont;

// ============================================================
// SCELLEMENT DE CIRE & PILE QUI GLISSE (/draft conv-2396,
// 06/12/2026, tour 3 proposition 1 « Goutte coulee & poincon ») :
//   - apres le clic sur « Valider le dossier », le sceau de cire
//     brique-terracotta (goutte fondue puis blason or grave du
//     code greffe) se pose, les etapes defilent en cascade, le
//     compteur de l'entete incremente ;
//   - s'il reste un autre dossier RCS non valide (d'abord parmi
//     les onglets ouverts, sinon dans le fonds), le dossier scelle
//     glisse a gauche et le suivant monte aussitot en saisie guidee.
// ============================================================

/// <summary>Prochain dossier non valide pret a monter de la pile apres scellement.</summary>
public sealed record DossierSuivantVue(string Numero, string Objet, string Siren);

/// <summary>Donnees du scellement de cire et de l'enchainement sur l'affaire ouverte.</summary>
/// <param name="Valides">Nombre total de dossiers valides au controle final (Etat.Valides).</param>
/// <param name="Greffe">Code du greffe grave dans le sceau (session active, sinon greffe par defaut).</param>
/// <param name="Suivant">Prochain dossier RCS non valide a enchainer ; null s'il n'en reste plus ou en fenetre sortie.</param>
public sealed record ScellementVue(int Valides, string Greffe, DossierSuivantVue? Suivant);

public sealed partial class SessionPlanTravail
{
    /// <summary>Calcule l'etat du scellement (compteur, greffe, prochain dossier a enchainer).</summary>
    private ScellementVue VueScellement(Dossier courant)
    {
        var greffe = SessionAgent.CodeGreffe is { Length: > 0 } code ? code : Greffes.Defaut.Code;
        return new ScellementVue(Etat.Valides.Count, greffe, DossierSuivantAValider(courant));
    }

    /// <summary>
    /// Le prochain dossier RCS non valide a enchainer apres <paramref name="courant"/> :
    /// d'abord un autre onglet d'affaire deja ouvert dans la barre (hors onglets sortis),
    /// sinon le dossier suivant des affaires connues (<see cref="AffairesConnues"/>). Null en fenetre sortie (pas de
    /// barre d'onglets) ou quand tous les dossiers connus sont deja valides.
    /// </summary>
    private DossierSuivantVue? DossierSuivantAValider(Dossier courant)
    {
        if (ModeFenetreVue) return null;

        // 1. Autres onglets d'affaires ouverts, en partant juste apres l'onglet courant.
        var onglets = Onglets.Onglets;
        if (onglets.Count > 1)
        {
            var codeCourant = CodeOngletAffaire(courant.Numero);
            var depart = -1;
            for (var i = 0; i < onglets.Count; i++)
                if (onglets[i].Code == codeCourant) { depart = i; break; }

            for (var k = 1; k <= onglets.Count; k++)
            {
                var o = onglets[(depart + k) % onglets.Count];
                if (o.Detache || NumeroDOngletAffaire(o.Code) is not { } num) continue;
                if (num == courant.Numero || EstValide(num)) continue;
                // Un dossier du greffe ne se valide pas d'ici (Pont/DossierDuGreffe.cs) : il n'est jamais le suivant de la pile.
                if (VientDuGreffe(num)) continue;
                var d = DossierDeNumero(num);
                if (d.SansDossierRcs) continue;
                return new DossierSuivantVue(d.Numero, d.Objet, d.Siren);
            }
        }

        // 2. Sinon, le prochain dossier RCS non valide des affaires connues (en bouclant apres le courant) : la pile a valider est
        // celle de la demonstration, serveur branche ou non (la palette, elle, n'en montre rien avec le serveur : Fonds).
        var fonds = AffairesConnues;
        var indexCourant = -1;
        for (var i = 0; i < fonds.Length; i++)
            if (fonds[i].Numero == courant.Numero) { indexCourant = i; break; }

        for (var k = 1; k <= fonds.Length; k++)
        {
            var d = fonds[(indexCourant + k) % fonds.Length];
            if (d.Numero == courant.Numero || d.SansDossierRcs || EstValide(d.Numero) || Reel(d.Numero) is not null) continue;
            return new DossierSuivantVue(d.Numero, d.Objet, d.Siren);
        }

        return null;
    }

    /// <summary>
    /// Enchaine sur le dossier suivant de la pile apres le glissement du dossier scelle :
    /// l'ouvre directement en saisie guidee (etapes + document), pret a etre controle et valide.
    /// </summary>
    private void OuvrirDossierSuivant(string numero)
    {
        if (ModeFenetreVue || string.IsNullOrWhiteSpace(numero)) return;
        OuvrirParNumero(numero);
        // En enchainement de validation, on pose la vue directement sur la saisie guidee
        // (etapes a droite du document) plutot que sur la fiche d'informations.
        if (NoeudSelectionne is { EstFiche: true })
        {
            NoeudSelectionne = ApercuNoeud;
            DonneesVisible = true;
        }
    }
}
