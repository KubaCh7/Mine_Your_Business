# Serwer zgłoszeń i licznika graczy

Vercel, projekt `mine-your-business-hotline`, adres https://mine-your-business-hotline.vercel.app. Gra rozmawia tylko z nim (`Core/Hotline`). W grze i w tym repo nie ma żadnego klucza.

- `POST /api/online`: gra mówi, że jest włączona, i dostaje liczbę graczy. Lista żyje tylko w pamięci i w Runtime Cache.
- `POST /api/report`: sprawdza zgłoszenie, pilnuje limitów (6 na godzinę z jednego domu, 50 na dobę razem) i zapisuje je w prywatnym Vercel Blob.
- `/`: strona ze zgłoszeniami. Bez klucza nic nie pokaże, na serwerze jest tylko jego skrót (`REPORTS_KEY_SHA256`).
- `"test": true` w zapytaniu: serwer odpowiada jak zawsze, ale nic nie zapisuje i nie liczy gracza.

Testy: `npm install && npm test`. Wgranie nowej wersji nie dzieje się samo po pushu.
