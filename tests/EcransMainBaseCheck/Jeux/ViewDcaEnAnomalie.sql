CREATE VIEW ViewDcaEnAnomalie
AS SELECT        idDsrcs = DSSRC_ID_DSRCS, numGestion = DSSRC_NUM_GESTION, dési = isnull(INSPM_DENOMINATION_USAGE, INSPP_PATRONYME + ' ' + INSPP_PRENOM_USAGE), dateCloture =
                         EXRCC_DATE_CLOTURE, idDepot = DPTRC_ID_DPTRC, numDepot = DPTRC_NUM_DEPOT, dateDepot =  DPTRC_DATE, HistoConfiBila = DPTRC_HISTO_DIFFU_CONFI,
                         HistoConfiResul = DPTRC_HISTO_RESULTAT_CONFI, HistoPresSimpl = DPTRC_HISTO_PRESENTATION_SIMPLIFIEE, ConfiBila, ConfiResul, PresSimpl, BilaAnomalie ,
                         ConfiAnomalie, ResulAnomalie, BilaSAnomalie, SimplAnomalie , dateDepotTri = DPTRC_DATE
FROM            DOSSIER_RCS LEFT JOIN
                         INSCRIT_PM ON INSPM_ID_DSRCS = DSSRC_ID_DSRCS LEFT JOIN
                         INSCRIT_PP ON INSPP_ID_DSRCS = DSSRC_ID_DSRCS INNER JOIN
                         ACTION_RCS ON ACTRC_ID_DSRCS = DSSRC_ID_DSRCS INNER JOIN
                         DEPOT_RCS ON DPTRC_ID_DPTRC = ACTRC_ID_DPTRC AND DPTRC_NUM_DEPOT_REMPLACE IS NULL INNER JOIN
                         EXERCICE ON EXRCC_ID_EXRCC = DPTRC_ID_EXRCC INNER JOIN
                         CATEGORIE_DEPOT ON R_CATEGORIED_VALEUR = DPTRC_CATEGORIE_DEPOT AND R_CATEGORIED_COMPTES_ANNUEL = 1 LEFT JOIN
                         ACTE_DEPOSE Bila ON Bila.ACTDP_ID_DPTRC = DPTRC_ID_DPTRC AND (Bila.ACTDP_ABREGE_PIECE = 'BILA' OR Bila.ACTDP_ABREGE_PIECE = 'DAPCPT' OR Bila.ACTDP_ABREGE_PIECE = 'DCEIRLAG' OR Bila.ACTDP_ABREGE_PIECE = 'DCEIRLRM') LEFT JOIN
                         ACTE_DEPOSE Confi ON Confi.ACTDP_ID_DPTRC = DPTRC_ID_DPTRC AND Confi.ACTDP_ABREGE_PIECE = 'CONFI' LEFT JOIN
                         ACTE_DEPOSE Resul ON Resul.ACTDP_ID_DPTRC = DPTRC_ID_DPTRC AND Resul.ACTDP_ABREGE_PIECE = 'RESUL' LEFT JOIN
                         ACTE_DEPOSE BilaS ON BilaS.ACTDP_ID_DPTRC = DPTRC_ID_DPTRC AND BilaS.ACTDP_ABREGE_PIECE = 'BILAS' LEFT JOIN
                         ACTE_DEPOSE Simpl ON Simpl.ACTDP_ID_DPTRC = DPTRC_ID_DPTRC AND Simpl.ACTDP_ABREGE_PIECE = 'SIMPL' OUTER apply
                             (SELECT        ConfiBila = DPTRC_DIFFUSABILITE_CONFIDENTIELLE, ConfiResul = DPTRC_RESULTAT_CONFIDENTIEL, PresSimpl = DPTRC_PRESENTATION_SIMPLIFIEE,
                                                         BilaExiste = CASE WHEN Bila.ACTDP_ID_ACDPS IS NOT NULL THEN 1 ELSE 0 END, BilaNumerise = CASE WHEN Bila.ACTDP_GUID_VIDIGED IS NOT NULL THEN 1 ELSE 0 END,
                                                         BilaEtatGeide = Bila.ACTDP_EDI_INFOGREFFE_Etat_GEIDE, BilaATransf = Bila.ACTDP_EDI_INFOGREFFE_Image_ATransferer, ConfiExiste = CASE WHEN Confi.ACTDP_ID_ACDPS IS NOT NULL
                                                         THEN 1 ELSE 0 END, ConfiNumerise = CASE WHEN Confi.ACTDP_GUID_VIDIGED IS NOT NULL THEN 1 ELSE 0 END, ConfiEtatGeide = Confi.ACTDP_EDI_INFOGREFFE_Etat_GEIDE,
                                                         ConfiATransf = Confi.ACTDP_EDI_INFOGREFFE_Image_ATransferer, ResulExiste = CASE WHEN Resul.ACTDP_ID_ACDPS IS NOT NULL THEN 1 ELSE 0 END,
                                                         ResulNumerise = CASE WHEN Resul.ACTDP_GUID_VIDIGED IS NOT NULL THEN 1 ELSE 0 END, ResulEtatGeide = Resul.ACTDP_EDI_INFOGREFFE_Etat_GEIDE,
                                                         ResulATransf = Resul.ACTDP_EDI_INFOGREFFE_Image_ATransferer, BilaSExiste = CASE WHEN BilaS.ACTDP_ID_ACDPS IS NOT NULL THEN 1 ELSE 0 END,
                                                         BilaSNumerise = CASE WHEN BilaS.ACTDP_GUID_VIDIGED IS NOT NULL THEN 1 ELSE 0 END, BilaSEtatGeide = BilaS.ACTDP_EDI_INFOGREFFE_Etat_GEIDE,
                                                         BilaSATransf = BilaS.ACTDP_EDI_INFOGREFFE_Image_ATransferer, SimplExiste = CASE WHEN Simpl.ACTDP_ID_ACDPS IS NOT NULL THEN 1 ELSE 0 END,
                                                         SimplNumerise = CASE WHEN Simpl.ACTDP_GUID_VIDIGED IS NOT NULL THEN 1 ELSE 0 END, SimplEtatGeide = Simpl.ACTDP_EDI_INFOGREFFE_Etat_GEIDE,
                                                         SimplATransf = Simpl.ACTDP_EDI_INFOGREFFE_Image_ATransferer) tmp1 OUTER apply
                             (SELECT        BilaManquant = ~ CONVERT(bit, BilaExiste) , BilaNonNumerise = ~ CONVERT(bit, BilaNumerise), ConfiManquant = CASE WHEN (ConfiBila = 1 OR
                                                         ConfiResul = 1) AND ConfiExiste = 0 THEN 1 ELSE 0 END, ConfiEnTrop = CASE WHEN ConfiBila = 0 AND ConfiResul = 0 AND ConfiExiste = 1 THEN 1 ELSE 0 END,
                                                         ConfiNonNumerise = CASE WHEN (ConfiBila = 1 OR
                                                         ConfiResul = 1) AND ConfiNumerise = 0 THEN 1 ELSE 0 END, ResulManquant = CASE WHEN ConfiResul = 1 AND ResulExiste = 0 THEN 1 ELSE 0 END, ResulEnTrop = CASE WHEN ConfiResul = 0 AND
                                                         ResulExiste = 1 THEN 1 ELSE 0 END, ResulNonNumerise = CASE WHEN ConfiResul = 1 AND ResulNumerise = 0 THEN 1 ELSE 0 END, BilaSManquant = CASE WHEN PresSimpl = 1 AND
                                                         BilaSExiste = 0 THEN 1 ELSE 0 END, BilaSEnTrop = CASE WHEN PresSimpl = 0 AND BilaSExiste = 1 THEN 1 ELSE 0 END, BilaSNonNumerise = CASE WHEN PresSimpl = 1 AND
                                                         BilaSNumerise = 0 THEN 1 ELSE 0 END, SimplManquant = CASE WHEN PresSimpl = 1 AND SimplExiste = 0 THEN 1 ELSE 0 END, SimplEnTrop = CASE WHEN PresSimpl = 0 AND
                                                         SimplExiste = 1 THEN 1 ELSE 0 END, SimplNonNumerise = CASE WHEN PresSimpl = 1 AND
                                                         SimplNumerise = 0 THEN 1 ELSE 0 END) tmp2 OUTER apply
                             (SELECT        BilaAnomalie = CASE WHEN BilaManquant = 1 THEN 'manquant' WHEN BilaNonNumerise = 1 THEN 'non numérisé' ELSE '' END,
                                                         ConfiAnomalie = CASE WHEN ConfiManquant = 1 THEN 'manquante' WHEN ConfiEnTrop = 1 THEN 'en trop ' + CASE WHEN ConfiNumerise = 1 THEN '(numérisée)' ELSE '(non numérisée)' END WHEN ConfiNonNumerise
                                                          = 1 THEN 'non numérisée' ELSE '' END,
                                                         ResulAnomalie = CASE WHEN ResulManquant = 1 THEN 'manquant' WHEN ResulEnTrop = 1 THEN 'en trop ' + CASE WHEN ResulNumerise = 1 THEN '(numérisé)' ELSE '(non numérisé)' END WHEN ResulNonNumerise
                                                          = 1 THEN 'non numérisé' ELSE '' END,
                                                         BilaSAnomalie = CASE WHEN BilaSManquant = 1 THEN 'manquant' WHEN BilaSEnTrop = 1 THEN 'en trop ' + CASE WHEN BilaSNumerise = 1 THEN '(numérisé)' ELSE '(non numérisé)' END WHEN BilaSNonNumerise
                                                          = 1 THEN 'non numérisé' ELSE '' END,
                                                         SimplAnomalie = CASE WHEN SimplManquant = 1 THEN 'manquante' WHEN SimplEnTrop = 1 THEN 'en trop ' + CASE WHEN SimplNumerise = 1 THEN '(numérisée)' ELSE '(non numérisée)' END WHEN SimplNonNumerise
                                                          = 1 THEN 'non numérisée' ELSE '' END ) tmp3
WHERE        DPTRC_DATE BETWEEN '2014-01-01' AND DATEADD(DAY, - 2, CONVERT(date, getdate()))
