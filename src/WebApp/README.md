# WebApp – front-end build

The WebApp is an ASP.NET Core MVC application. Its front-end libraries are installed with **pnpm** and bundled with **Vite**. No CDN is used; everything is served from `wwwroot/dist`.

## Libraries

| Library | Used for |
|---|---|
| Bootstrap 5 (+ `@popperjs/core`) | Layout, navbar, forms, tables, buttons |
| jQuery 3.7 | Required by the validation libraries only (Bootstrap 5 doesn't need jQuery) |
| jquery-validation + jquery-validation-unobtrusive | Client-side validation based on the `data-val-*` attributes the ASP.NET Core tag helpers render |
| Vite (dev dependency) | Bundling and minification |

`pnpm-workspace.yaml` forces one jQuery version for the whole dependency tree (`overrides`): `jquery-validation-unobtrusive` has its own jQuery dependency, and a second copy would break validation.

## Commands

Run these in the `WebApp` folder:

```
pnpm install              # install the exact versions from pnpm-lock.yaml
pnpm audit                # check the dependencies for known vulnerabilities
pnpm run build            # bundle the assets into wwwroot/dist
pnpm run dev              # Vite dev server (port 7005)
pnpm outdated             # show newer versions
```

Run `pnpm run build` before running the .NET project locally: `wwwroot/dist` is a build output.

## What is bundled where

Sources live in `Assets/`, the output goes to `wwwroot/dist/` (see `vite.config.js`):

| Entry | Contents | Output | Loaded by |
|---|---|---|---|
| `Assets/main.js` | Bootstrap CSS + JS (with Popper), `site.css`, `site.js` | `js/main.min.js`, `css/main.min.css` | `Views/Shared/_Layout.cshtml` (every page) |
| `Assets/validation.js` | jQuery (as global, via `jquery-global.js`), jquery-validation, jquery-validation-unobtrusive | `js/validation.min.js` | `Views/Shared/_ValidationScriptsPartial.cshtml` (pages with a form) |

Vite also emits a small shared runtime chunk (`js/rolldown-runtime-<hash>.js`) that both entries import. The bundles are ES modules, so the views load them with `<script type="module">`. The entry file names have no hash; `asp-append-version` adds cache busting.

## Docker

The `Dockerfile` installs the dependencies with `pnpm install --frozen-lockfile`, fails the build on high or critical vulnerabilities (`pnpm audit --audit-level high`), and runs `pnpm run build` before `dotnet publish`.
