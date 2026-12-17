// Testy pluginów ustawiają zmienne środowiskowe procesu (konfiguracja czytana przed zbudowaniem hosta) — klasy nie mogą biec równolegle.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
