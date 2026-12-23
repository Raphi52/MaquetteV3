-- EDI-077 : LE GENRE DE DOSSIER D'UN COURRIER EN TEXTE UNICODE (plan-ed72ac5b, conv-3033, 23/12/2026).
-- apres: EDI-076_courriers-neufs
--
-- EDI-076 a pose edi.ModeleCourrier.EntiteSource en varchar ; regles.md R1 veut nvarchar partout (ModeleV3Check en etait rouge). Memes valeurs, meme controle.
ALTER TABLE edi.ModeleCourrier DROP CONSTRAINT CK_ModeleCourrier_EntiteSource;
ALTER TABLE edi.ModeleCourrier ALTER COLUMN EntiteSource nvarchar(16) NOT NULL;
ALTER TABLE edi.ModeleCourrier WITH CHECK ADD CONSTRAINT CK_ModeleCourrier_EntiteSource CHECK (EntiteSource IN (N'INSTANCE', N'PROC_COLL', N'DOSSIER_RCS'));
