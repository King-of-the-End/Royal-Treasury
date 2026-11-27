# Royal Treasury

**A web-based reference compendium for tabletop role-playing games.**

Royal Treasury brings rules and character-reference material together in one place, with a consistent interface for exploring a range of game topics. The aim is simple: make a large collection of reference information easier to browse and use.

**[Open the live website](https://royal-treasury.onrender.com/)**

## What you can explore

The public website is organised into the following reference sections:

- **Rules** — gameplay reference material
- **Races** — character ancestry options
- **Background** — character backgrounds
- **Classes** — character classes
- **Spells** — spell reference
- **Feats** — character abilities and options
- **Items** — equipment and item reference
- **Bestiary** — creatures and monsters

The sections give visitors a starting point for finding information without having to navigate multiple unrelated resources.

## Why this project exists

I wanted to make a collection of information more accessible through a single, structured website. Royal Treasury became an opportunity to work on the engineering behind that idea: organising content, developing a usable interface, and maintaining a web application as its scope grows.

While the subject matter is tabletop gaming, the underlying software problems are widely applicable: how to represent structured information, keep different parts of a system organised, and make the resulting application useful to someone else.

## Technology and project structure

Royal Treasury is a **C#/.NET web application**. The repository includes a component-based interface and separate folders for application models and services, along with static web assets.

Key parts of the repository include:

| Location | Purpose |
| --- | --- |
| `Components/` | User-interface components and pages |
| `Models/` | Application data models |
| `Services/` | Application services and related logic |
| `wwwroot/` | Static web assets |
| `Program.cs` | Application startup and configuration |
| `Dockerfile` | Container build configuration |
| `Website of Everything.csproj` | .NET project file |

This separation helps keep the project easier to navigate and change as new reference material and features are added.

## Engineering focus

Developing Royal Treasury involves the same habits that matter in larger software and engineering projects:

- **Structuring information:** organising related content into clear, discoverable categories.
- **Component organisation:** separating interface elements, models, and services so the project remains understandable.
- **Debugging:** investigating issues in application behaviour, builds, and local development.
- **Documentation:** making the project easier for another developer to understand and run.
- **Deployment:** taking a web application beyond source code and making it available online.

## Run locally

Install a compatible **.NET SDK** for the target framework specified in the project file. From the repository root:

```bash
dotnet restore "Website of Everything.csproj"
dotnet run --project "Website of Everything.csproj"
```

Follow the local URL printed by the application. If environment-specific configuration is needed, check the project settings before running it. **Do not commit secrets or private configuration values.**

The repository also includes a `Dockerfile` for container-based deployment.

## Next steps

Possible areas for continued development include improving reference navigation, simplifying content maintenance, expanding automated testing, and strengthening application reliability.

## Links

- **Live website:** https://royal-treasury.onrender.com/
- **Source code:** https://github.com/King-of-the-End/Royal-Treasury

---

*Royal Treasury is a personal software project. References to third-party game content do not imply affiliation with or endorsement by its original creators. Check the relevant licences and rights before reusing or redistributing reference material.*
