# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

@.claude/backend-standards.md

## Commands

```bash
dotnet build     # compile
dotnet run       # start the API (http://localhost:5000)
```

Swagger UI is available at `http://localhost:5000/swagger` when running in Development.  
No automated tests exist in this project.

## Non-Obvious Rules

- **All code and documentation must be in English** — conversation language doesn't matter, the codebase is English-only.
- **Always use `{}` for every conditional and loop body**, even single-line ones (`if`, `else`, `for`, `foreach`, `while`).

## Project in One Line

.NET 8 Minimal API that streams AI-powered software project estimations using Cache-Augmented Generation (CAG) with the Gemini API.
