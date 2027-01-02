namespace RigV3Desktop.Pont.EcransGeneres;

/// <summary>« Relances des sociétés sans activité » (SSAC2A de RIG v2, lot 32 du plan-30d57fd7, 02/01/2027). Lecteur : Serveur/Socle/EcransGeneres/LecteurRelancesSansActivite.cs ; « Relancer » :
/// EcrivainRelancesSansActivite.cs.</summary>
public sealed class DomaineRelancesSansActivite : IDomaineEcrans
{
    private const string Periode = "Deux ans atteints entre (jusqu'à aujourd'hui par défaut)", Delai = "Délai supplémentaire (mois)", Numeros = "Numéros de gestion (du | au)";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_SSAC2A", Titre = "Relances des sociétés sans activité", Sujet = "sociétés à relancer",
            Forme = FormeEcran.File, ParametresCherchent = true,
            Recherche = "Rechercher une société, un numéro de gestion, un SIREN…",
            Criteres = [Periode, Delai, Numeros],
            Parametres = [Champ.Periode(Periode), Delai, Numeros, Champ.Case("Me nommer comme interlocuteur")],
            Valider = "Relancer", Gestes = ["Relancer"],
            Rang = 6,
            Etats = EtatsEcran.Trois("À relancer", "En cours", "Relancée"),
            Groupes = ["Jamais relancées"],
            Sections =
            [
                new("Société à relancer", "Les sociétés immatriculées sans activité depuis deux ans, encore en vie et jamais relancées pour ce motif.", false, []),
                new("Relance", "« Relancer » enregistre la relance du jour et sa limite à trois mois, puis met dans la file des éditions la lettre recommandée au siège, l'imprimé de La Poste et la liste du lot.", false, []),
            ],
            Lignes =
            [
                new("Alpha Projets SAS · 2023 B 00011", "immatriculée le 12/01/2024 · deux ans le 12/01/2026", "Jamais relancées", "AFaire", []),
                new("Bêta Holding SARL · 2023 B 00024", "immatriculée le 02/02/2024 · deux ans le 02/02/2026", "Jamais relancées", "AFaire", []),
                new("Gamma Patrimoine SCI · 2023 D 00007", "immatriculée le 20/02/2024 · deux ans le 20/02/2026", "Jamais relancées", "AFaire", []),
                new("Delta Services SASU · 2023 B 00058", "immatriculée le 27/02/2024 · deux ans le 27/02/2026", "Jamais relancées", "AFaire", []),
                new("Epsilon Conseil SARL · 2023 B 00061", "immatriculée le 04/03/2024 · deux ans le 04/03/2026", "Jamais relancées", "AFaire", []),
                new("Zêta Immobilier SCI · 2023 D 00012", "immatriculée le 11/03/2024 · deux ans le 11/03/2026", "Jamais relancées", "AFaire", []),
            ],
        },
    ];
}
