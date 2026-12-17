import json,sys
wykaz=json.load(open(sys.argv[1]))
PIT="https://api.sejm.gov.pl/eli/acts/DU/2026/592/text.pdf"
AKT="Ustawa o podatku dochodowym od osób fizycznych, t.j. Dz.U. 2026 poz. 592"
def r(klucz,wartosc,od,do,jedn,url=PIT,akt=AKT):
    return {"klucz":klucz,"wartosc":wartosc,"obowiazujeOd":od,"obowiazujeDo":do,"zrodlo":{"url":url,"akt":akt,"jednostka":jedn},"zweryfikowanoDnia":"2026-12-17","status":"Zweryfikowana"}
G368=["3","4","5","6","8"]
metody=[
 {"kod":"liniowa","jednostka":"art. 22i ust. 1, 2 i 5 (stawka z Wykazu; współczynnik do 2,0 — warunki ust. 2 pkt 1–3 deklaruje podatnik)","algorytm":"Liniowy","rodzaje":["SrodekTrwaly"],"stawkaZWykazu":True,"maksWspolczynnik":2.0},
 {"kod":"degresywna","jednostka":"art. 22k ust. 1 (maszyny i urządzenia gr. 3–6 i 8, środki transportu bez samochodów osobowych; współczynnik do 2,0)","algorytm":"Degresywny","rodzaje":["SrodekTrwaly"],"grupyKst":G368+["7"],"wykluczoneKst":["741"],"stawkaZWykazu":True,"maksWspolczynnik":2.0},
 {"kod":"indywidualna","jednostka":"art. 22j ust. 1–3 (używane lub ulepszone, po raz pierwszy wprowadzone do ewidencji podatnika)","algorytm":"Liniowy","rodzaje":["SrodekTrwaly"],"wymaganeOswiadczenia":["uzywany_lub_ulepszony"],"warianty":[
   {"kod":"gr_3_6_8_do_25000","jednostka":"art. 22j ust. 1 pkt 1 lit. a — 24 miesiące","grupyKst":G368,"wartoscDo":25000,"minMiesiecy":24},
   {"kod":"gr_3_6_8_do_50000","jednostka":"art. 22j ust. 1 pkt 1 lit. b — 36 miesięcy","grupyKst":G368,"wartoscOd":25000,"wartoscDo":50000,"minMiesiecy":36},
   {"kod":"gr_3_6_8_powyzej_50000","jednostka":"art. 22j ust. 1 pkt 1 lit. c — 60 miesięcy","grupyKst":G368,"wartoscOd":50000,"minMiesiecy":60},
   {"kod":"srodki_transportu","jednostka":"art. 22j ust. 1 pkt 2 — 30 miesięcy","grupyKst":["7"],"minMiesiecy":30},
   {"kod":"budowle","jednostka":"art. 22j ust. 1 pkt 3 — 10 lat (budowle)","grupyKst":["2"],"minMiesiecy":120},
   {"kod":"budynki_102_104","jednostka":"art. 22j ust. 1 pkt 3 — 10 lat (budynki o stawce innej niż 2,5%: rodzaje 102, 104)","grupyKst":["102","104"],"minMiesiecy":120},
   {"kod":"budynki_103_109_kioski","jednostka":"art. 22j ust. 1 pkt 3 lit. a i b — 3 lata (103, 109 trwale związane z gruntem, kioski, domki kempingowe, budynki zastępcze)","grupyKst":["103","109"],"minMiesiecy":36}]},
 {"kod":"wnip_liniowa","jednostka":"art. 22m ust. 1, 3 i 4 (okres minimalny wg rodzaju WNiP)","algorytm":"Liniowy","rodzaje":["Wnip"],"warianty":[
   {"kod":"licencje_programy_prawa_autorskie","jednostka":"art. 22m ust. 1 pkt 1 — 24 miesiące","minMiesiecy":24},
   {"kod":"licencje_filmy_emisja","jednostka":"art. 22m ust. 1 pkt 2 — 24 miesiące","minMiesiecy":24},
   {"kod":"prace_rozwojowe","jednostka":"art. 22m ust. 1 pkt 3 — 12 miesięcy","minMiesiecy":12},
   {"kod":"pozostale","jednostka":"art. 22m ust. 1 pkt 4 — 60 miesięcy","minMiesiecy":60},
   {"kod":"spoldzielcze_prawo_lokal_uzytkowy","jednostka":"art. 22m ust. 4 — 2,5%","stalaStawkaProc":2.5},
   {"kod":"spoldzielcze_prawo_art_22g_ust_10","jednostka":"art. 22m ust. 4 (wartość wg art. 22g ust. 10) — 1,5%","stalaStawkaProc":1.5}]},
 {"kod":"jednorazowa_niskocenna","jednostka":"art. 22f ust. 3 (wartość początkowa do 10 000 zł; odpis w miesiącu oddania do używania albo następnym)","algorytm":"Jednorazowy","rodzaje":["SrodekTrwaly","Wnip"],"maksWartosc":10000,"miesiacOdpisu":"PrzyjecieLubNastepny"},
 {"kod":"jednorazowa_de_minimis","jednostka":"art. 22k ust. 7–13 (mali podatnicy i rozpoczynający działalność; gr. 3–8 bez samochodów osobowych; pomoc de minimis)","algorytm":"Jednorazowy","rodzaje":["SrodekTrwaly"],"grupyKst":G368+["7"],"wykluczoneKst":["741"],"limitRoczny":True,"miesiacOdpisu":"OdWprowadzeniaWRoku","wymaganeOswiadczenia":["maly_podatnik_lub_rozpoczecie_dzialalnosci","pomoc_de_minimis"]},
 {"kod":"jednorazowa_art_22k_ust_14","jednostka":"art. 22k ust. 14–18 (fabrycznie nowe gr. 3–6 i 8; limit 100 000 zł; wartość jednego środka ≥ 10 000 zł — ust. 15 pkt 1)","algorytm":"Jednorazowy","rodzaje":["SrodekTrwaly"],"grupyKst":G368,"minWartosc":10000,"limitRoczny":True,"miesiacOdpisu":"OdWprowadzeniaWRoku","wymaganeOswiadczenia":["fabrycznie_nowy"]},
]
wyk=[{"pozycja":w["pozycja"],"stawka":float(w["stawka"]) if '.' in w["stawka"] else int(w["stawka"]),"symbol":w["symbol"],"opis":w["opis"]} for w in wykaz]
NBP="https://api.nbp.pl/api/exchangerates/rates/a/eur/"
out=[
 r("st.metody_amortyzacji",metody,"2026-01-01",None,"art. 22f ust. 3, art. 22h ust. 1–2 i 4, art. 22i ust. 1–2 i 5, art. 22j ust. 1–3, art. 22k ust. 1, 7–18, art. 22m ust. 1–4"),
 r("st.wykaz_stawek",wyk,"2026-01-01",None,"załącznik nr 1 — Wykaz rocznych stawek amortyzacyjnych (143 pozycje; symbole KŚT jak w Wykazie)"),
 r("st.limity_jednorazowe",[
   {"metoda":"jednorazowa_de_minimis","kwotaPln":213000,"jednostka":"art. 22k ust. 7 i 12: 50 000 EUR × 4,2586 (kurs średni NBP 2025-10-01, tabela 190/A/NBP/2025) = 212 930 zł → 213 000 zł"},
   {"metoda":"jednorazowa_art_22k_ust_14","kwotaPln":100000,"jednostka":"art. 22k ust. 14"}],"2026-01-01","2026-12-31","art. 22k ust. 7, 12 i 14",
   url=PIT+" ; "+NBP+"2025-10-01/"),
 r("st.limity_jednorazowe",[
   {"metoda":"jednorazowa_de_minimis","kwotaPln":219000,"jednostka":"art. 22k ust. 7 i 12: 50 000 EUR × 4,3770 (kurs średni NBP 2026-10-01, tabela 191/A/NBP/2026) = 218 850 zł → 219 000 zł"},
   {"metoda":"jednorazowa_art_22k_ust_14","kwotaPln":100000,"jednostka":"art. 22k ust. 14"}],"2027-01-01","2027-12-31","art. 22k ust. 7, 12 i 14 (bez zmian w Dz.U. 2026 poz. 1585)",
   url=PIT+" ; https://api.sejm.gov.pl/eli/acts/DU/2026/1585/text.pdf ; "+NBP+"2026-10-01/"),
 r("st.ksiegowanie_amortyzacji",{"poleKwoty":"pozostale_wydatki","jednostka":"objaśnienie 13 wzoru — kolumna 13 „pozostałe wydatki” obejmuje amortyzację środków trwałych"},"2025-01-01","2025-12-31","objaśnienie 13 do wzoru księgi",
   url="https://api.sejm.gov.pl/eli/acts/DU/2019/2544/text.pdf",akt="Rozporządzenie Ministra Finansów z dnia 23 grudnia 2019 r. w sprawie prowadzenia podatkowej księgi przychodów i rozchodów (Dz.U. 2019 poz. 2544)"),
 r("st.ksiegowanie_amortyzacji",{"poleKwoty":"pozostale_wydatki","jednostka":"objaśnienie 13 wzoru — kolumna 15 „pozostałe wydatki” obejmuje amortyzację środków trwałych"},"2026-01-01",None,"objaśnienie 13 do wzoru księgi",
   url="https://api.sejm.gov.pl/eli/acts/DU/2025/1299/text.pdf",akt="Rozporządzenie Ministra Finansów i Gospodarki z dnia 6 września 2025 r. w sprawie prowadzenia podatkowej księgi przychodów i rozchodów (Dz.U. 2025 poz. 1299)"),
]
json.dump(out,open(sys.argv[2],'w',encoding='utf-8'),ensure_ascii=False,indent=2)
