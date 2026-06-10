# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

@.claude/backend-standards.md
@.claude/frontend-standards.md

## Repository Structure

```
root/
├── backend/   ← .NET 8 Minimal API
├── ui/        ← Next.js 16 frontend
└── .claude/   ← AI assistant context files
```

## Commands

```bash
# Backend
cd backend && dotnet build
cd backend && dotnet run       # API starts at http://localhost:5000
                               # Swagger UI at http://localhost:5000/swagger (Development only)

# Frontend
cd ui && npm run dev           # dev server at http://localhost:3000
cd ui && npm run build         # production build
```

No automated tests exist in this project.

## Non-Obvious Rules

- **All code and documentation must be in English.**
- **Always use `{}` for every conditional and loop body**, even single-line ones.
- **Postman collection** (`backend/CagDemo.postman_collection.json`) must be kept in sync with the API — update it whenever an endpoint is added, modified, or removed.

## Project in One Line

.NET 8 Minimal API + Next.js 16 frontend that streams AI-powered software project estimations using Cache-Augmented Generation (CAG) with the Gemini API.
