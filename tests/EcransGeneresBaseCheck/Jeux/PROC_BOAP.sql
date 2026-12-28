-- « Avis préalable au BODACC » (BOAP de RIG v2, lot 39 du plan-9ec7f16d, 25/12/2026) : un avis validé, un avis en réclamation. Les gestes : Apres/PROC_BOAP.gestes.
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe, EstEnCours) VALUES
    (3930001, ''D2600393001'', ''PM FONDS VALIDE'', ''V'', ''BOAP'', ''20260102'', ''20260103'', 0), (3930002, ''D2600393002'', ''PM FONDS RECLAME'', ''N'', ''BOAP'', ''20260104'', NULL, 0);';
