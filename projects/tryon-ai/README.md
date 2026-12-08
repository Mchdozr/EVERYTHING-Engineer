# TryOn.AI – AI Virtual Try-On

Web app that generates a try-on image from a user photo and a garment image using generative AI.

**Features**
- Upload studio (person + garment), result view and gallery
- Auth and profile (Supabase Auth), subscription / credit model
- Multi-language UI
- Supabase Edge Functions: `generate` (calls the Fashn.ai API), `check-status` (polls the job), `webhook` (receives results)
- Supabase Postgres migrations

**Stack:** React, TypeScript, Tailwind CSS, Vite, Supabase (Auth, Postgres, Edge Functions), Fashn.ai API

Set `FASHN_API_KEY` as a Supabase secret before deploying the functions.
