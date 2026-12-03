# Vitalis — instrucciones para Claude Code

Leé y respetá, en este orden:
1. `AGENTS.md` — reglas del proyecto (dueños de archivos, colores, toasts, roles, qué no hacer sin consultar).
2. `docs/31-diseno-de-pantallas.md` — cómo debe verse y comportarse cada pantalla. Una pantalla que no lo cumple no está terminada.
3. `docs/29-coordinacion-claude-antigravity.md` — reparto con otros agentes (Antigravity, DeepSeek).

Antes de decir "terminé" en el frontend: `npx ng build`, `npx ng test --no-watch`, y revisión a 1366 × 768.
En el backend: `dotnet test` (la cantidad de tests no baja). Sin commits: los hace José.
