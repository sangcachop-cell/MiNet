namespace MiNet.Data.Helpers
{
    /// <summary>
    /// Curated real GitHub repository catalog (fetched live from api.github.com with real owner avatars)
    /// and diverse Vietnamese IT community content pools used by BulkDatasetSeeder.
    /// </summary>
    internal static class BulkDatasetCatalog
    {
        internal sealed record RealRepoSeed(
            string FullName,
            string Description,
            string Language,
            int Stars,
            int Forks,
            string OwnerAvatarUrl);

        internal static readonly RealRepoSeed[] RealGitHubRepos =
        {
            new("public-apis/public-apis", "A collective list of free APIs", "Python", 505514, 57486, "https://avatars.githubusercontent.com/u/51121562?v=4"),
            new("morluto/rea", "Reverse engineer anything, Reimagine everything. RE anything from app behavior down to native binaries. Discord: https://discord.gg/reatools", "TypeScript", 504732, 120663, "https://avatars.githubusercontent.com/u/76467478?v=4"),
            new("freeCodeCamp/freeCodeCamp", "freeCodeCamp.org's open-source codebase and curriculum. Learn math, programming, and computer science for free.", "TypeScript", 460389, 46909, "https://avatars.githubusercontent.com/u/9892522?v=4"),
            new("EbookFoundation/free-programming-books", ":books: Freely available programming books", "Python", 403992, 67356, "https://avatars.githubusercontent.com/u/14127308?v=4"),
            new("openclaw/openclaw", "The AI that really does things. Any OS. Any Platform. The lobster way. 🦞", "TypeScript", 396466, 83255, "https://avatars.githubusercontent.com/u/252820863?v=4"),
            new("donnemartin/system-design-primer", "Learn how to design large-scale systems. Prep for the system design interview. Includes Anki flashcards.", "Python", 380813, 59545, "https://avatars.githubusercontent.com/u/5458997?v=4"),
            new("nilbuild/developer-roadmap", "Interactive roadmaps, guides and other educational content to help developers grow in their careers.", "TypeScript", 374136, 45508, "https://avatars.githubusercontent.com/u/4921183?v=4"),
            new("vinta/awesome-python", "The definitive list that answers \"I want to do X in Python, which tool should I use?\"", "Python", 341055, 29253, "https://avatars.githubusercontent.com/u/652070?v=4"),
            new("affaan-m/ECC", "The agent harness performance optimization system. Skills, instincts, memory, security, and research-first development for Claude Code, Codex, Opencode, Cursor and beyond.", "JavaScript", 325079, 47539, "https://avatars.githubusercontent.com/u/124439313?v=4"),
            new("deepseek-ai/deepseek-harness", "DeepSeek Harness: Everything is a Plugin.", "TypeScript", 297586, 37467, "https://avatars.githubusercontent.com/u/148330874?v=4"),
            new("practical-tutorials/project-based-learning", "Curated list of project-based tutorials", "Python", 291870, 36936, "https://avatars.githubusercontent.com/u/89421154?v=4"),
            new("NousResearch/hermes-agent", "The agent that grows with you", "Python", 274548, 62725, "https://avatars.githubusercontent.com/u/134168893?v=4"),
            new("react/react", "The library for web and native user interfaces.", "JavaScript", 251532, 51920, "https://avatars.githubusercontent.com/u/102812?v=4"),
            new("anomalyco/opencode", "The open source coding agent.", "Rust", 234502, 32248, "https://avatars.githubusercontent.com/u/66570915?v=4"),
            new("TheAlgorithms/Python", "All Algorithms implemented in Python", "Python", 226861, 51388, "https://avatars.githubusercontent.com/u/20487725?v=4"),
            new("firecrawl/firecrawl", "Firecrawl is the knowledge infrastructure to make your agents smarter. It connects your agents to the web, and to Alexandria, our library of everything else.", "TypeScript", 221961, 11686, "https://avatars.githubusercontent.com/u/135057108?v=4"),
            new("yt-dlp/yt-dlp", "A feature-rich command-line audio/video downloader", "Python", 216783, 19250, "https://avatars.githubusercontent.com/u/79589310?v=4"),
            new("DietrichGebert/ponytail", "Makes your AI agent think like the laziest senior dev in the room. The best code is the code you never wrote.", "JavaScript", 216560, 12742, "https://avatars.githubusercontent.com/u/137048761?v=4"),
            new("n8n-io/n8n", "Fair-code workflow automation platform with native AI capabilities. Combine visual building with custom code, self-host or cloud, 400+ integrations.", "TypeScript", 214687, 61895, "https://avatars.githubusercontent.com/u/45487711?v=4"),
            new("vuejs/vue", "This is the repo for Vue 2. For Vue 3, go to https://github.com/vuejs/core", "TypeScript", 210600, 33561, "https://avatars.githubusercontent.com/u/6128107?v=4"),
            new("anthropics/skills", "Public repository for Agent Skills", "Python", 209849, 24547, "https://avatars.githubusercontent.com/u/76263028?v=4"),
            new("microsoft/markitdown", "Python tool for converting files and office documents to Markdown.", "Python", 202864, 15576, "https://avatars.githubusercontent.com/u/6154722?v=4"),
            new("avelino/awesome-go", "A curated list of awesome Go frameworks, libraries and software", "Go", 200521, 13868, "https://avatars.githubusercontent.com/u/31996?v=4"),
            new("tensorflow/tensorflow", "An Open Source Machine Learning Framework for Everyone", "C++", 200267, 76830, "https://avatars.githubusercontent.com/u/15658638?v=4"),
            new("trekhleb/javascript-algorithms", "📝 Algorithms and data structures implemented in JavaScript with explanations and links to further readings", "JavaScript", 196762, 30932, "https://avatars.githubusercontent.com/u/3000285?v=4"),
            new("stablyai/orca", "Orca lets you run a fleet of bots with your own subscription (e.g. Claude Code, Grok, Agy, Codex). Available on desktop, mobile and remote runtime.", "TypeScript", 196507, 12725, "https://avatars.githubusercontent.com/u/127256420?v=4"),
            new("microsoft/vscode", "Visual Studio Code", "TypeScript", 194576, 43460, "https://avatars.githubusercontent.com/u/6154722?v=4"),
            new("ultraworkers/claw-code", "An agent-managed museum exhibit, built in Rust with Gajae-Code / LazyCodex — developed and maintained with no human intervention.", "Rust", 194292, 106567, "https://avatars.githubusercontent.com/u/272961631?v=4"),
            new("ollama/ollama", "Get up and running with Inkling, Kimi, GLM, MiniMax, DeepSeek, gpt-oss, Qwen, Gemma and other models.", "Go", 190759, 19718, "https://avatars.githubusercontent.com/u/151674099?v=4"),
            new("Significant-Gravitas/AutoGPT", "AutoGPT gives you a team of AI experts for research, content, sales, and operations. Use the managed platform or self-host with your own infrastructure and model access.", "Python", 188620, 45773, "https://avatars.githubusercontent.com/u/130738209?v=4"),
            new("flutter/flutter", "Flutter makes it easy and fast to build beautiful apps for mobile and beyond", "Dart", 181729, 31524, "https://avatars.githubusercontent.com/u/14101776?v=4"),
            new("twbs/bootstrap", "The most popular HTML, CSS, and JavaScript framework for developing responsive, mobile first projects on the web.", "JavaScript", 175217, 78689, "https://avatars.githubusercontent.com/u/2918581?v=4"),
            new("huggingface/transformers", "🤗 Transformers: the model-definition framework for state-of-the-art machine learning models in text, vision, audio, and multimodal models, for both inference and training.", "Python", 170026, 35541, "https://avatars.githubusercontent.com/u/25720743?v=4"),
            new("clash-verge-rev/clash-verge-rev", "A modern GUI client based on Tauri, designed to run in Windows, macOS and Linux for tailored proxy experience", "Rust", 165968, 11879, "https://avatars.githubusercontent.com/u/152534467?v=4"),
            new("nextlevelbuilder/ui-ux-pro-max-skill", "An AI skill that provides design intelligence for building professional UI/UX across multiple platforms.", "Python", 165688, 17361, "https://avatars.githubusercontent.com/u/246974152?v=4"),
            new("AUTOMATIC1111/stable-diffusion-webui", "Stable Diffusion web UI", "Python", 165427, 30370, "https://avatars.githubusercontent.com/u/20920490?v=4"),
            new("langgenius/dify", "Build Agentic workflows, RAG pipelines, with rich AI model and tool support on one collaborative workspace. Deploy on cloud, VPC, or self-hosted, so teams move from prototype to production without rebuilding the stack.", "Python", 163349, 25899, "https://avatars.githubusercontent.com/u/127165244?v=4"),
            new("Graphify-Labs/graphify", "Turn any codebase, with its docs, SQL schemas, configs, and PDFs, into a queryable knowledge graph. A /graphify skill for Claude Code, Cursor, Codex, and Gemini CLI: local deterministic AST parsing, every edge explained, no vector store.", "Python", 162775, 15738, "https://avatars.githubusercontent.com/u/297659074?v=4"),
            new("farion1231/cc-switch", "A cross-platform desktop All-in-One assistant for Claude Code, Codex, OpenCode,DeepSeek Harness and more. Only official website: ccswitch.io", "Rust", 162586, 10551, "https://avatars.githubusercontent.com/u/44939412?v=4"),
            new("anthropics/claude-code", "Claude Code is an agentic coding tool that lives in your terminal, understands your codebase, and helps you code faster by executing routine tasks, explaining complex code, and handling git workflows - all through natural language commands.", "TypeScript", 159749, 24791, "https://avatars.githubusercontent.com/u/76263028?v=4"),
            new("langflow-ai/langflow", "Langflow is a powerful tool for building and deploying AI-powered agents and workflows.", "Python", 157386, 10525, "https://avatars.githubusercontent.com/u/85702467?v=4"),
            new("github/spec-kit", "💫 Toolkit to help you get started with SDD or any other process!", "Python", 156283, 14014, "https://avatars.githubusercontent.com/u/9919?v=4"),
            new("Comfy-Org/ComfyUI", "The most powerful and modular diffusion model GUI, api and backend with a graph/nodes interface. The fastest local inference engine in the world.", "Python", 152065, 18313, "https://avatars.githubusercontent.com/u/166579949?v=4"),
            new("airbnb/javascript", "JavaScript Style Guide", "JavaScript", 148008, 26434, "https://avatars.githubusercontent.com/u/698437?v=4"),
            new("iptv-org/iptv", "Collection of publicly available IPTV channels from all over the world", "TypeScript", 147179, 8780, "https://avatars.githubusercontent.com/u/55937028?v=4"),
            new("garrytan/gstack", "Ship agent-written code you can trust: review, QA, a destructive-command guard and PRs that carry their own evidence, for Claude Code and other coding agents.", "TypeScript", 144995, 21470, "https://avatars.githubusercontent.com/u/19957?v=4"),
            new("vercel/next.js", "The React Framework", "JavaScript", 144067, 32192, "https://avatars.githubusercontent.com/u/14985020?v=4"),
            new("yangshun/tech-interview-handbook", "Curated coding interview preparation materials for busy software engineers", "TypeScript", 144021, 16918, "https://avatars.githubusercontent.com/u/1315101?v=4"),
            new("ggml-org/llama.cpp", "LLM inference in C/C++", "C++", 139879, 27447, "https://avatars.githubusercontent.com/u/134263123?v=4"),
            new("openai/codex", "Coding agent that runs in your terminal", "Rust", 139191, 22026, "https://avatars.githubusercontent.com/u/14957082?v=4"),
            new("golang/go", "The Go programming language", "Go", 138378, 19626, "https://avatars.githubusercontent.com/u/4314092?v=4"),
            new("excalidraw/excalidraw", "Virtual whiteboard for sketching hand-drawn like diagrams", "TypeScript", 137684, 16683, "https://avatars.githubusercontent.com/u/59452120?v=4"),
            new("rustdesk/rustdesk", "An open-source remote desktop application designed for self-hosting, as an alternative to TeamViewer.", "Rust", 136401, 22524, "https://avatars.githubusercontent.com/u/71636191?v=4"),
            new("Leonxlnx/taste-skill", "Agent skills that give coding agents taste: art direction, reference images and a browser check instead of generic AI pages", "JavaScript", 131339, 8922, "https://avatars.githubusercontent.com/u/219127460?v=4"),
            new("shadcn-ui/ui", "Composable, accessible components with thoughtful defaults. Build your own component library with code you can customize, extend, and make your own.", "TypeScript", 131048, 11123, "https://avatars.githubusercontent.com/u/139895814?v=4"),
            new("Chalarangelo/30-seconds-of-code", "Coding articles to level up your development skills", "JavaScript", 129784, 12498, "https://avatars.githubusercontent.com/u/8281875?v=4"),
            new("pbakaus/impeccable", "The design vocabulary for your coding agent. Steer with polish and bolder, review with critique and audit, catch AI slop before it ships.", "Rust", 128505, 7845, "https://avatars.githubusercontent.com/u/43004?v=4"),
            new("kubernetes/kubernetes", "Production-Grade Container Scheduling and Management", "Go", 127825, 44603, "https://avatars.githubusercontent.com/u/13629408?v=4"),
            new("earendil-works/pi", "AI agent toolkit: unified LLM API, agent loop, TUI, coding agent CLI", "TypeScript", 127775, 16630, "https://avatars.githubusercontent.com/u/207902832?v=4"),
            new("JuliusBrussee/caveman", "why use many token when few token do trick. Skill + local proxy for coding agents: shorter answers, smaller tool output, every original recoverable.", "Go", 127647, 7490, "https://avatars.githubusercontent.com/u/104168679?v=4"),
            new("react/react-native", "A framework for building native applications using React", "C++", 127170, 25510, "https://avatars.githubusercontent.com/u/102812?v=4"),
            new("TauricResearch/TradingAgents", "TradingAgents: Towards Agentic Finance Research", "TypeScript", 126789, 24194, "https://avatars.githubusercontent.com/u/192884433?v=4"),
            new("addyosmani/agent-skills", "Production-grade engineering skills for AI coding agents.", "JavaScript", 125778, 13116, "https://avatars.githubusercontent.com/u/110953?v=4"),
            new("electron/electron", ":electron: Build cross-platform desktop apps with JavaScript, HTML, and CSS", "C++", 124418, 17992, "https://avatars.githubusercontent.com/u/13409222?v=4"),
            new("thedotmack/claude-mem", "Persistent Context Across Sessions for Every Agent – Captures everything your agent does during sessions, compresses it with AI, and injects relevant context back into future sessions. Works with Claude Code, OpenClaw, Codex, Gemini, Hermes", "TypeScript", 123452, 10863, "https://avatars.githubusercontent.com/u/683968?v=4"),
            new("2dust/v2rayN", "A GUI client for Windows, Linux and macOS, support Xray and sing-box and others", "C#", 123228, 16541, "https://avatars.githubusercontent.com/u/31833384?v=4"),
            new("paperclipai/paperclip", "The open-source app everyone uses to manage agents at work", "TypeScript", 123092, 20568, "https://avatars.githubusercontent.com/u/264498616?v=4"),
            new("nodejs/node", "Node.js JavaScript runtime ✨🐢🚀✨", "JavaScript", 122621, 37543, "https://avatars.githubusercontent.com/u/9950313?v=4"),
            new("godotengine/godot", "Godot Engine – Multi-platform 2D and 3D game engine", "C++", 122493, 28039, "https://avatars.githubusercontent.com/u/6318500?v=4"),
            new("rust-lang/rust", "Empowering everyone to build reliable and efficient software.", "Rust", 121795, 16219, "https://avatars.githubusercontent.com/u/5430905?v=4"),
            new("mrdoob/three.js", "JavaScript 3D Library.", "JavaScript", 121708, 37378, "https://avatars.githubusercontent.com/u/97088?v=4"),
            new("jaywcjlove/awesome-mac", " This project is dedicated to collecting high-quality macOS software and organizing them systematically by different categories for easy search and use.", "Swift", 121320, 11516, "https://avatars.githubusercontent.com/u/1680273?v=4"),
            new("tauri-apps/tauri", "Build smaller, faster, and more secure desktop and mobile applications with a web frontend.", "Rust", 113879, 4311, "https://avatars.githubusercontent.com/u/54536011?v=4"),
            new("tt-a1i/archify", "Turn any idea, plan, or codebase into an interactive diagram or one-page answer: 10 diagram types, Architecture Diagnosis, Story video and PR walkthroughs. An Agent Skill for Claude Code, Codex, Cursor and more.", "JavaScript", 112379, 7712, "https://avatars.githubusercontent.com/u/53142663?v=4"),
            new("microsoft/TypeScript", "TypeScript is a superset of JavaScript that compiles to clean JavaScript output.", "Go", 112096, 13983, "https://avatars.githubusercontent.com/u/6154722?v=4"),
            new("fatedier/frp", "A fast reverse proxy to help you expose a local server behind a NAT or firewall to the internet.", "Go", 111205, 15381, "https://avatars.githubusercontent.com/u/7346661?v=4"),
            new("denoland/deno", "A modern runtime for JavaScript and TypeScript.", "Rust", 109141, 6637, "https://avatars.githubusercontent.com/u/42048915?v=4"),
            new("ruvnet/RuView", "π RuView turns commodity WiFi signals into real-time spatial intelligence, vital sign monitoring, and presence detection — all without a single pixel of video.", "Rust", 107794, 14037, "https://avatars.githubusercontent.com/u/2934394?v=4"),
            new("microsoft/terminal", "The new Windows Terminal and the original Windows console host, all in the same place!", "C++", 105694, 9774, "https://avatars.githubusercontent.com/u/6154722?v=4"),
            new("localsend/localsend", "An open-source cross-platform alternative to AirDrop", "Dart", 104916, 6129, "https://avatars.githubusercontent.com/u/120677616?v=4"),
            new("NationalSecurityAgency/ghidra", "Ghidra is a software reverse engineering (SRE) framework", "Java", 103471, 11885, "https://avatars.githubusercontent.com/u/11298292?v=4"),
            new("oven-sh/bun", "Incredibly fast JavaScript runtime, bundler, test runner, and package manager – all in one", "Rust", 97423, 5253, "https://avatars.githubusercontent.com/u/108928776?v=4"),
            new("zed-industries/zed", "Code at the speed of thought – Zed is a high-performance, multiplayer code editor from the creators of Atom and Tree-sitter.", "Rust", 97253, 12201, "https://avatars.githubusercontent.com/u/79345384?v=4"),
            new("infiniflow/ragflow", "RAGFlow is an agent-native database: a Retrieval-Augmented Generation (RAG) engine that grew into context infrastructure.", "Go", 95701, 11649, "https://avatars.githubusercontent.com/u/69962740?v=4"),
            new("iluwatar/java-design-patterns", "Design patterns implemented in Java", "Java", 94984, 27277, "https://avatars.githubusercontent.com/u/582346?v=4"),
            new("astral-sh/uv", "An extremely fast Python package and project manager, written in Rust.", "Rust", 93494, 4002, "https://avatars.githubusercontent.com/u/115962839?v=4"),
            new("bitcoin/bitcoin", "Bitcoin Core integration/staging tree", "C++", 92498, 39651, "https://avatars.githubusercontent.com/u/528860?v=4"),
            new("opencv/opencv", "Open Source Computer Vision Library", "C++", 92109, 57178, "https://avatars.githubusercontent.com/u/5009934?v=4"),
            new("syncthing/syncthing", "Open Source Continuous File Synchronization", "Go", 91857, 5691, "https://avatars.githubusercontent.com/u/7628018?v=4"),
            new("gohugoio/hugo", "The world’s fastest framework for building websites.", "Go", 90778, 8534, "https://avatars.githubusercontent.com/u/29385237?v=4"),
            new("rtk-ai/rtk", "CLI proxy that reduces LLM token consumption by 60-90% on common dev commands. Single Rust binary, zero dependencies", "Rust", 90400, 5882, "https://avatars.githubusercontent.com/u/258253854?v=4"),
            new("gin-gonic/gin", "Gin is a high-performance HTTP web framework written in Go. It provides a Martini-like API but with significantly better performance—up to 40 times faster—thanks to httprouter. Gin is designed for building REST APIs, web applications, and m", "Go", 89748, 8861, "https://avatars.githubusercontent.com/u/7894478?v=4"),
            new("storytold/photocraft", "PhotoCraft: An open-source photo editor written from scratch in pure Rust", "Rust", 85202, 14772, "https://avatars.githubusercontent.com/u/76897702?v=4"),
            new("junegunn/fzf", ":cherry_blossom: A command-line fuzzy finder", "Go", 84967, 3180, "https://avatars.githubusercontent.com/u/700826?v=4"),
            new("jesseduffield/lazygit", "simple terminal UI for git commands", "Go", 84536, 3262, "https://avatars.githubusercontent.com/u/8456633?v=4"),
            new("spring-projects/spring-boot", "Spring Boot helps you to create Spring-powered, production-grade applications and services with absolute minimum fuss.", "Java", 82014, 41990, "https://avatars.githubusercontent.com/u/317776?v=4"),
            new("netdata/netdata", "Full-stack observability · Metrics · Logs · Traces · Flows · Topology · Infrastructure · APM · NPM · DBM · RUM · Synthetics · Cloud · AI SRE · OpenTelemetry · SNMP · NetFlow/IPFIX/sFlow · IPMI · Redfish · 2000+ integrations", "Go", 81954, 6773, "https://avatars.githubusercontent.com/u/43390781?v=4"),
            new("AppFlowy-IO/AppFlowy", "Bring projects, wikis, and teams together with AI. AppFlowy is the AI collaborative workspace where you achieve more without losing control of your data. The leading open source Notion alternative.", "Dart", 80664, 6514, "https://avatars.githubusercontent.com/u/86002201?v=4"),
            new("caddyserver/caddy", "Fast and extensible multi-platform HTTP/1-2-3 web server with automatic HTTPS", "Go", 80255, 5443, "https://avatars.githubusercontent.com/u/12955528?v=4"),
            new("elastic/elasticsearch", "Free and Open Source, Distributed, RESTful Search Engine", "Java", 79610, 26139, "https://avatars.githubusercontent.com/u/6764390?v=4"),
            new("grafana/grafana", "The open and composable observability and data visualization platform. Visualize metrics, logs, and traces from multiple sources like Prometheus, Loki, Elasticsearch, InfluxDB, Postgres and many more.", "Go", 78621, 15101, "https://avatars.githubusercontent.com/u/7195757?v=4"),
            new("tesseract-ocr/tesseract", "Tesseract Open Source OCR Engine (main repository)", "C++", 77983, 10962, "https://avatars.githubusercontent.com/u/8401422?v=4"),
            new("ocornut/imgui", "Dear ImGui: Bloat-free Graphical User interface for C++ with minimal dependencies", "C++", 77544, 12094, "https://avatars.githubusercontent.com/u/8225057?v=4"),
            new("nomic-ai/gpt4all", "GPT4All: Run Local LLMs on Any Device. Open-source and available for commercial use.", "C++", 77335, 8248, "https://avatars.githubusercontent.com/u/102670180?v=4"),
            new("unionlabs/union", "The trust-minimized, zero-knowledge bridging protocol, designed for censorship resistance, extremely high security, and usage in decentralized finance.", "Rust", 73680, 3892, "https://avatars.githubusercontent.com/u/129756567?v=4"),
            new("nektos/act", "Run your GitHub Actions locally 🚀", "Go", 72970, 2149, "https://avatars.githubusercontent.com/u/3813618?v=4"),
            new("dani-garcia/vaultwarden", "Unofficial Bitwarden compatible server written in Rust, formerly known as bitwarden_rs", "Rust", 72891, 3663, "https://avatars.githubusercontent.com/u/725423?v=4"),
            new("moby/moby", "The Moby Project - a collaborative project for the container ecosystem to assemble container-based systems", "Go", 72409, 19286, "https://avatars.githubusercontent.com/u/27259197?v=4"),
            new("LadybirdBrowser/ladybird", "Truly independent web browser", "Rust", 72341, 3495, "https://avatars.githubusercontent.com/u/134672918?v=4"),
            new("protocolbuffers/protobuf", "Protocol Buffers - Google's data interchange format", "C++", 72245, 16403, "https://avatars.githubusercontent.com/u/26310541?v=4"),
            new("concord-net/FlClash", "A multi-platform proxy client based on ClashMeta,simple and easy to use, open-source and ad-free.", "Dart", 71451, 4775, "https://avatars.githubusercontent.com/u/361377415?v=4"),
            new("BurntSushi/ripgrep", "ripgrep recursively searches directories for a regex pattern while respecting your gitignore", "Rust", 71149, 3153, "https://avatars.githubusercontent.com/u/456674?v=4"),
            new("swiftlang/swift", "The Swift Programming Language", "Swift", 70723, 11054, "https://avatars.githubusercontent.com/u/42816656?v=4"),
            new("prometheus/prometheus", "The Prometheus monitoring system and time series database.", "Go", 68443, 11149, "https://avatars.githubusercontent.com/u/3380462?v=4"),
            new("2dust/v2rayNG", "A V2Ray client for Android, support Xray core and v2fly core", "Kotlin", 68075, 8939, "https://avatars.githubusercontent.com/u/31833384?v=4"),
            new("TheAlgorithms/Java", "All Algorithms implemented in Java", "Java", 67599, 21591, "https://avatars.githubusercontent.com/u/20487725?v=4"),
            new("termux/termux-app", "Termux - a terminal emulator application for Android OS extendible by variety of packages.", "Java", 67433, 8783, "https://avatars.githubusercontent.com/u/8104776?v=4"),
            new("Niko1221/Strata", "Big AI models on any consumer hardware: one-click install for Windows / Linux / Mac. Strata inference engine supports all Intel, AMD, Nvidia and Apple hardware.", "C++", 66336, 7388, "https://avatars.githubusercontent.com/u/86886444?v=4"),
            new("traefik/traefik", "The Cloud Native Application Proxy", "Go", 66033, 6383, "https://avatars.githubusercontent.com/u/14280338?v=4"),
            new("kdn251/interviews", "Everything you need to know to get the job.", "Java", 65569, 12880, "https://avatars.githubusercontent.com/u/16903644?v=4"),
            new("topjohnwu/Magisk", "The Magic Mask for Android", "Kotlin", 64945, 19887, "https://avatars.githubusercontent.com/u/7337301?v=4"),
            new("boykopovar/AnyPS5", "Tool for automatic PS5 executables porting to Linux and Windows", "C++", 63976, 6214, "https://avatars.githubusercontent.com/u/184076081?v=4"),
            new("Solido/awesome-flutter", "An awesome list that curates the best Flutter libraries, tools, tutorials, articles and more.", "Dart", 62271, 6959, "https://avatars.githubusercontent.com/u/1295961?v=4"),
            new("jellyfin/jellyfin", "The Free Software Media System - Server Backend & API", "C#", 60702, 6023, "https://avatars.githubusercontent.com/u/45698031?v=4"),
            new("spring-projects/spring-framework", "Spring Framework", "Java", 60365, 39820, "https://avatars.githubusercontent.com/u/317776?v=4"),
            new("shadowsocks/shadowsocks-windows", "A C# port of shadowsocks", "C#", 59448, 16061, "https://avatars.githubusercontent.com/u/3006190?v=4"),
            new("PowerShell/PowerShell", "PowerShell for every system!", "C#", 56596, 8600, "https://avatars.githubusercontent.com/u/11524380?v=4"),
            new("WerWolv/ImHex", "🔍 A Hex Editor for Reverse Engineers, Programmers and people who value their retinas when working at 3 AM.", "C++", 56387, 2674, "https://avatars.githubusercontent.com/u/10835354?v=4"),
            new("vsouza/awesome-ios", "A curated list of awesome iOS ecosystem, including Objective-C and Swift Projects", "Swift", 54362, 7032, "https://avatars.githubusercontent.com/u/484656?v=4"),
            new("JetBrains/kotlin", "The Kotlin Programming Language.", "Kotlin", 53815, 6514, "https://avatars.githubusercontent.com/u/878437?v=4"),
            new("dbeaver/dbeaver", "Free universal database tool and SQL client", "Java", 52733, 4509, "https://avatars.githubusercontent.com/u/34743864?v=4"),
            new("apple/container", "A tool for creating and running Linux containers using lightweight virtual machines on a Mac. It is written in Swift, and optimized for Apple silicon.", "Swift", 52448, 1817, "https://avatars.githubusercontent.com/u/10639145?v=4"),
            new("skylot/jadx", "Dex to Java decompiler", "Java", 52395, 6017, "https://avatars.githubusercontent.com/u/118523?v=4"),
            new("google/guava", "Google core libraries for Java", "Java", 51929, 11260, "https://avatars.githubusercontent.com/u/1342004?v=4"),
            new("team-spotube/spotube", "🎧 Open source music streaming app! Available for both desktop & mobile!", "Kotlin", 51428, 2469, "https://avatars.githubusercontent.com/u/263316120?v=4"),
            new("iina/iina", "The modern video player for macOS.", "Swift", 47601, 3037, "https://avatars.githubusercontent.com/u/35151645?v=4"),
            new("files-community/Files", "A modern file manager that helps users organize their files and folders.", "C#", 47380, 3093, "https://avatars.githubusercontent.com/u/65931357?v=4"),
            new("lysine-dev/okhttp", "A meticulous HTTP client for the JVM, Android, and GraalVM.", "Kotlin", 47141, 9284, "https://avatars.githubusercontent.com/u/265085928?v=4"),
            new("android/architecture-samples", "A collection of samples to discuss and showcase different architectural tools and patterns for Android apps.", "Kotlin", 45933, 11829, "https://avatars.githubusercontent.com/u/32689599?v=4"),
            new("exelban/stats", "macOS system monitor in your menu bar", "Swift", 44127, 1711, "https://avatars.githubusercontent.com/u/13332412?v=4"),
            new("ShareX/ShareX", "ShareX is a free and open-source application that enables users to capture or record any area of their screen with a single keystroke. It also supports uploading images, text, and various file types to a wide range of destinations.", "C#", 42438, 4181, "https://avatars.githubusercontent.com/u/5548736?v=4"),
            new("Alamofire/Alamofire", "Elegant HTTP Networking in Swift", "Swift", 42396, 7632, "https://avatars.githubusercontent.com/u/7774181?v=4"),
            new("vorssaint/vorssaint-utils", "Free and open-source macOS menu bar toolkit.", "Swift", 39256, 2176, "https://avatars.githubusercontent.com/u/259901989?v=4"),
            new("dotnet/aspnetcore", "ASP.NET Core is a cross-platform .NET framework for building modern cloud-based web applications on Windows, Mac, or Linux.", "C#", 38582, 10901, "https://avatars.githubusercontent.com/u/9141961?v=4"),
            new("PhilJay/MPAndroidChart", "A powerful 🚀 Android chart view / graph view library, supporting line- bar- pie- radar- bubble- and candlestick charts as well as scaling, panning and animations.", "Kotlin", 38174, 8949, "https://avatars.githubusercontent.com/u/6759734?v=4"),
            new("KnifeLemon/Filee", "Free, open-source file converter. Convert 300+ formats offline by drag & drop — images, PDF, Word, Excel, PowerPoint, HWP/HWPX, video, audio, e-books and archives. No upload, no Office needed..", "C#", 37649, 2126, "https://avatars.githubusercontent.com/u/13937016?v=4"),
            new("utmapp/UTM", "Virtual machines for iOS and macOS", "Swift", 37405, 1954, "https://avatars.githubusercontent.com/u/49966544?v=4"),
            new("permissionlesstech/bitchat", "bluetooth mesh chat, IRC vibes", "Swift", 37391, 5912, "https://avatars.githubusercontent.com/u/220183803?v=4"),
            new("RikkaApps/Shizuku", "Using system APIs directly with adb/root privileges from normal apps through a Java process started with app_process.", "Kotlin", 37226, 4071, "https://avatars.githubusercontent.com/u/31959043?v=4"),
            new("shadowsocks/shadowsocks-android", "A shadowsocks client for Android", "Kotlin", 36900, 11360, "https://avatars.githubusercontent.com/u/3006190?v=4"),
            new("hiddify/hiddify-app", "Multi-platform auto-proxy client, supporting Sing-box, X-ray, TUIC, Hysteria, Reality, Trojan, SSH etc. It’s an open-source, secure and ad-free.", "Dart", 35228, 3359, "https://avatars.githubusercontent.com/u/126981719?v=4"),
            new("MonitorControl/MonitorControl", "🖥 Control your display's brightness & volume on your Mac as if it was a native Apple Display. Use Apple Keyboard keys or custom shortcuts. Shows the native macOS OSDs.", "Swift", 35055, 1061, "https://avatars.githubusercontent.com/u/66435613?v=4"),
            new("iOfficeAI/OfficeCLI", "OfficeCLI is the first and best Office suite purpose-built for AI agents to read, edit, and automate Word, Excel, and PowerPoint files. Free, open-source, single binary, no Office installation required.", "C#", 34160, 2355, "https://avatars.githubusercontent.com/u/145246968?v=4"),
            new("k1tbyte/Wand-Enhancer", "Advanced UX and interoperability extension for Wand (WeMod) app", "C#", 33753, 3119, "https://avatars.githubusercontent.com/u/96521396?v=4"),
            new("shadowsocks/ShadowsocksX-NG", "Shadowsocks GUI client for mac OS", "Swift", 32858, 7671, "https://avatars.githubusercontent.com/u/3006190?v=4"),
            new("DevToys-app/DevToys", "A Swiss Army knife for developers.", "C#", 32413, 1813, "https://avatars.githubusercontent.com/u/161959666?v=4"),
            new("AvaloniaUI/Avalonia", "Develop Desktop, Embedded, Mobile and WebAssembly apps with C# and XAML. The future of .NET UI", "C#", 31963, 2943, "https://avatars.githubusercontent.com/u/14075148?v=4"),
            new("JunkFood02/Seal", "🦭 Video/Audio Downloader for Android, based on yt-dlp", "Kotlin", 31787, 1676, "https://avatars.githubusercontent.com/u/69683722?v=4"),
            new("librepods-org/librepods", "AirPods liberated from Apple's ecosystem.", "Kotlin", 31324, 1966, "https://avatars.githubusercontent.com/u/296429189?v=4"),
            new("ente/ente", "💚 End-to-end encrypted cloud for everything.", "Dart", 31184, 2009, "https://avatars.githubusercontent.com/u/64603161?v=4"),
            new("microsoft/calculator", "Windows Calculator: A simple yet powerful calculator that ships with Windows", "C#", 31096, 5835, "https://avatars.githubusercontent.com/u/6154722?v=4"),
            new("alibaba/p3c", "Alibaba Java Coding Guidelines pmd implements and IDE plugin", "Kotlin", 30849, 7929, "https://avatars.githubusercontent.com/u/1961952?v=4"),
            new("rxhanson/Rectangle", "Move and resize windows on macOS with keyboard shortcuts and snap areas", "Swift", 30537, 1071, "https://avatars.githubusercontent.com/u/13651296?v=4"),
            new("jordanbaird/Ice", "Powerful menu bar manager for macOS", "Swift", 30264, 1091, "https://avatars.githubusercontent.com/u/90936861?v=4"),
            new("dnSpy/dnSpy", ".NET debugger and assembly editor", "C#", 29632, 5753, "https://avatars.githubusercontent.com/u/67931932?v=4"),
            new("manaflow-ai/cmux", "Open source Ghostty-based macOS terminal with vertical tabs and notifications for AI coding agents. Built for multitasking, organization, and programmability.", "Swift", 29250, 2771, "https://avatars.githubusercontent.com/u/171392238?v=4"),
            new("microsoft/semantic-kernel", "Integrate cutting-edge LLM technology quickly and easily into your apps", "C#", 28898, 4932, "https://avatars.githubusercontent.com/u/6154722?v=4"),
            new("NickeManarin/ScreenToGif", "🎬 ScreenToGif allows you to record a selected area of your screen, edit and save it as a gif or video.", "C#", 28098, 2399, "https://avatars.githubusercontent.com/u/14798947?v=4"),
            new("Devolutions/UniGetUI", "UniGetUI: The Graphical Interface for your package managers. Could be terribly described as a package manager manager to manage your package managers", "C#", 27876, 1026, "https://avatars.githubusercontent.com/u/6097418?v=4"),
            new("icsharpcode/ILSpy", ".NET Decompiler with support for PDB generation, ReadyToRun, Metadata (&more) - cross-platform!", "C#", 27362, 3866, "https://avatars.githubusercontent.com/u/343434?v=4"),
            new("mitesh77/Best-Flutter-UI-Templates", "completely free for everyone. Its build-in Flutter Dart.", "Dart", 22867, 4761, "https://avatars.githubusercontent.com/u/38649435?v=4"),
            new("ImranR98/Obtainium", "Get Android app updates straight from the source.", "Dart", 22826, 761, "https://avatars.githubusercontent.com/u/30463115?v=4"),
            new("iampawan/FlutterExampleApps", "[Example APPS] Basic Flutter apps, for flutter devs.", "Dart", 21486, 3745, "https://avatars.githubusercontent.com/u/12619420?v=4"),
            new("flutter/samples", "A collection of Flutter examples and demos", "Dart", 19299, 7814, "https://avatars.githubusercontent.com/u/14101776?v=4"),
            new("flutter-team-archive/plugins", "Plugins for Flutter maintained by the Flutter team", "Dart", 17699, 9541, "https://avatars.githubusercontent.com/u/243856884?v=4"),
            new("getlantern/lantern", "Open-source VPN for speed, privacy, and censorship circumvention. Free to download on Android, iOS, Windows, macOS, and Linux.", "Dart", 17240, 11035, "https://avatars.githubusercontent.com/u/624178?v=4"),
            new("KaringX/karing", "Simple & Powerful proxy utility, Support routing rules for clash/sing-box", "Dart", 16701, 1397, "https://avatars.githubusercontent.com/u/131734194?v=4"),
            new("bagisto/opensource-ecommerce-mobile-app", "This open-source mobile ecommerce app seamlessly transforms your Bagisto store into a powerful mobile platform, providing real-time synchronization of products and categories.", "Dart", 16210, 344, "https://avatars.githubusercontent.com/u/43133047?v=4"),
        };

        internal static readonly string[] FirstNames =
        {
            "Minh", "Duc", "Gia", "Khanh", "Hoang", "Anh", "Bao", "Chau", "Dat", "Duy",
            "Giang", "Hai", "Hanh", "Hieu", "Huy", "Khoa", "Lan", "Linh", "Long", "Mai",
            "Nam", "Nga", "Ngoc", "Nhan", "Nhi", "Phuc", "Phuong", "Quan", "Quang", "Quynh",
            "Son", "Tam", "Tan", "Thao", "Thinh", "Thu", "Thuy", "Tien", "Toan", "Trang",
            "Tri", "Trung", "Tuan", "Tung", "Uyen", "Van", "Viet", "Vinh", "Vy", "Yen",
            "Kiet", "Loc", "Nhat", "Phat", "Tai", "Thang", "Thanh", "Thien", "Truong", "Vu"
        };

        internal static readonly string[] MiddleNames =
        {
            "Quoc", "Minh", "Thanh", "Ngoc", "Hoai", "Gia", "Duy", "Phuong", "Tuan", "Khanh",
            "Hoang", "Trung", "Xuan", "Thien", "Bao", "Anh", "Kim", "Huu", "Nhat", "Duc",
            "Hong", "Thu", "My", "Quang"
        };

        internal static readonly string[] LastNames =
        {
            "Nguyen", "Tran", "Le", "Pham", "Hoang", "Huynh", "Phan", "Vu", "Vo", "Dang",
            "Bui", "Do", "Ho", "Ngo", "Duong", "Ly", "Truong", "Dinh", "Trinh", "Mai",
            "Lam", "Cao", "Ta", "Chu", "Thai", "Luong", "Ha", "Chau"
        };

        internal static readonly string[] RoleTracks =
        {
            "Backend .NET Engineer", "Flutter & Dart Developer", "Frontend TypeScript Engineer",
            "Oracle & Database Engineer", "DevOps / SRE Engineer", "Application Security Engineer",
            "AI/ML & RAG Engineer", "Rust Systems Developer", "QA Automation Lead",
            "Tech Lead & Solutions Architect", "Java Spring Boot Developer", "Android Kotlin Engineer",
            "iOS SwiftUI Developer", "Node.js & NestJS Engineer", "Cloud Platform Engineer",
            "C++20 Low-Latency Developer", "Data Platform Engineer", "Full-Stack Next.js Engineer",
            "Open-Source Maintainer", "Distributed Systems Engineer", "Go Microservices Developer",
            "Site Reliability Engineer", "Mobile Performance Engineer", "UI/UX & Design Systems Dev",
            "Realtime WebRTC Engineer"
        };

        internal static readonly string[] BioFocusAreas =
        {
            "tối ưu EF Core 10, SignalR và Oracle AI Database 26ai cho hệ thống chịu tải cao",
            "xây app Flutter đa nền tảng mượt 60fps, đồng bộ realtime và hỗ trợ offline-first",
            "thiết kế design system chuẩn WCAG AA, TypeScript strict và tối ưu Core Web Vitals",
            "soi execution plan Oracle, tối ưu index tổng hợp và xử lý tranh chấp khóa giao dịch",
            "tự động hóa Docker multi-stage, Kubernetes readiness/liveness và GitHub Actions CI/CD",
            "triển khai OAuth2/PKCE, JWT rotation, CSP headers và rà soát bảo mật OWASP",
            "xây RAG pipeline với Python, Ollama local LLM và hybrid search BM25 + vector",
            "viết dịch vụ async hiệu năng cao bằng Rust Tokio, zero-copy parsing và WebRTC",
            "phát triển bộ E2E Playwright, integration test schema cô lập và contract testing",
            "chia sẻ kiến trúc Modular Monolith, review PR có tâm và viết tài liệu kỹ thuật rõ ràng",
            "xây microservices hướng sự kiện với Spring Boot, Kafka và observability OpenTelemetry",
            "phát triển ứng dụng Android hiện đại dùng Kotlin Coroutines, Flow và Jetpack Compose",
            "tối ưu bộ nhớ, Swift Concurrency và trải nghiệm animation mượt trên iOS",
            "thiết kế API gateway, Redis rate limiter và keyset pagination cho dữ liệu lớn",
            "giám sát SLO/SLI bằng Prometheus, Grafana, Loki và xử lý sự cố production",
            "xử lý luồng dữ liệu độ trễ thấp, memory pool và lock-free queue trong C++20",
            "dựng pipeline ETL sạch sẽ bằng Python, DuckDB và chuẩn hóa chất lượng dữ liệu",
            "làm sản phẩm SaaS toàn diện với Next.js App Router, Prisma và PostgreSQL",
            "đóng góp mã nguồn mở, viết CLI developer tools và rút ngắn thời gian build của team",
            "nghiên cứu hệ thống phân tán, caching đa tầng, backpressure và graceful shutdown"
        };

        internal static readonly string[] BioQuirks =
        {
            "Thích uống cà phê sữa đá lúc soi log production.",
            "Tin rằng code tốt nhất là đoạn code có thể xóa bớt.",
            "Hay ghi chép postmortem để cả team không vấp lại bug cũ.",
            "Cuối tuần thường thử benchmark các thư viện mới trên GitHub.",
            "Mê bàn phím cơ, terminal tối giản và test chạy dưới 1 phút.",
            "Luôn ưu tiên đo p95/p99 thực tế thay vì đoán mò hiệu năng.",
            "Thích hướng dẫn sinh viên IT làm đồ án chuyên ngành thực chiến.",
            "Tôn chỉ làm việc: rõ ràng hơn thông minh, ổn định hơn hào nhoáng.",
            "Đam mê đọc source code các repo lớn để học tư duy kiến trúc.",
            "Chuyên săn mấy con bug race condition chỉ nổ lúc 2 giờ sáng.",
            "Thích biến những tài liệu dài 50 trang thành checklist 10 gạch đầu dòng.",
            "Đang tập chạy bộ 5km mỗi sáng để cân bằng với 8 tiếng ngồi màn hình.",
            "Hay chia sẻ tip debug thực tế và review PR nhẹ nhàng cho anh em.",
            "Quan tâm mạnh đến bảo mật ứng dụng và trải nghiệm Dark Mode chỉn chu.",
            "Thích tối ưu từng truy vấn thừa để giảm chi phí server cho team.",
            "Sẵn sàng trao đổi về kiến trúc hệ thống, phỏng vấn IT và mã nguồn mở."
        };

        internal static readonly string[][] LanguageSets =
        {
            new[] { "C#", "SQL", "TypeScript" },
            new[] { "Dart", "Kotlin", "Swift" },
            new[] { "TypeScript", "JavaScript", "CSS" },
            new[] { "Python", "SQL", "Go" },
            new[] { "Rust", "C++", "Go" },
            new[] { "Go", "Shell", "YAML" },
            new[] { "Java", "Kotlin", "SQL" },
            new[] { "C#", "Dart", "SQL", "TypeScript" },
            new[] { "Python", "TypeScript", "Rust" },
            new[] { "Swift", "Kotlin", "Dart" },
            new[] { "Java", "TypeScript", "Go" },
            new[] { "C++", "Rust", "Python" },
            new[] { "C#", "Go", "SQL" },
            new[] { "TypeScript", "Python", "CSS", "SQL" },
            new[] { "Dart", "C#", "JavaScript" },
            new[] { "Rust", "TypeScript", "Shell" }
        };

        internal static readonly string[] PostContextPrefixes =
        {
            "",
            "Cập nhật nhanh sau buổi tối tối ưu hệ thống: ",
            "Ghi chú thực chiến sprint tuần này: ",
            "Vừa gặp ca này trên môi trường staging nên note lại cho anh em: ",
            "Sau 2 tiếng soi trace và đo đạc lại thì chốt được cách này: ",
            "Kinh nghiệm rút ra khi scale dữ liệu lên gấp 4 lần: ",
            "Chia sẻ một tip nhỏ tụi mình mới áp dụng trong dự án thật: ",
            "Hôm nay ngồi review PR cho team thấy case khá hay: ",
            "Mới benchmark lại trên máy test cục bộ xong: ",
            "Một bài học nhớ đời trước đợt bảo vệ đồ án / release: ",
            "Ai đang gặp tình huống tương tự có thể tham khảo hướng này: ",
            "Tiện dọn nợ kỹ thuật cuối tuần nên share lại luôn: "
        };

        internal static readonly string[] PostNaturalClosers =
        {
            "",
            "\nTeam các bạn thường xử lý case này theo hướng nào?",
            "\nAnh em nào cần số liệu benchmark chi tiết cứ bình luận bên dưới nhé.",
            "\nMất gần một buổi chiều mới lần ra nguyên nhân gốc, note lại đây cho đỡ quên.",
            "\nAi có cách viết gọn hoặc an toàn hơn nữa góp ý giúp mình với!",
            "\nÁp dụng xong thấy log sạch hẳn, nhìn đồ thị p95 mà nhẹ cả người.",
            "\nMọi người đã gặp bẫy tương tự khi chuyển lên production chưa?",
            "\nĐể đây làm tài liệu tham khảo cho đợt onboarding thành viên mới luôn.",
            "\nĐúng là viết thêm 1 bài integration test tự động yên tâm hơn hẳn."
        };

        internal static readonly string[] DeviceModelsAndroid =
        {
            "Pixel 9 Pro", "Pixel 8a", "Samsung Galaxy S25", "Samsung Galaxy S24 Ultra",
            "Xiaomi 14", "OnePlus 13", "Nothing Phone (2a)", "OPPO Find X8"
        };

        internal static readonly string[] DeviceModelsIos =
        {
            "iPhone 16 Pro", "iPhone 16", "iPhone 15 Pro Max", "iPhone 15",
            "iPhone 14 Pro", "iPad Air M2"
        };

        internal static readonly (string FileUrl, string Caption, bool IsImage)[] SeedChatAttachments =
        {
            ("/attachments/chat/seed-chat-img-01.jpg", "Gửi bạn ảnh chụp setup môi trường test chạy song song Web + Flutter.", true),
            ("/attachments/chat/seed-chat-img-02.jpg", "Mình chụp lại màn hình kiểm tra độ tương phản Dark Mode nè.", true),
            ("/attachments/chat/seed-chat-img-03.jpg", "Ảnh sơ đồ kiến trúc mình vừa vẽ nháp cho buổi review chiều nay.", true),
            ("/attachments/chat/seed-chat-img-04.jpg", "Gửi tấm ảnh góc làm việc cuối tuần tranh thủ tối ưu query Oracle.", true),
            ("/attachments/chat/seed-chat-img-05.jpg", "Ảnh minh họa layout 2 cột mới sau khi fix tràn ngang 390px.", true),
            ("/attachments/chat/seed-chat-img-06.jpg", "Đính kèm ảnh kết quả chạy bộ test xanh toàn tập đây bạn!", true),
            ("/attachments/chat/seed-chat-doc-01.md", "Mình gửi file báo cáo benchmark Oracle 26ai (`seed-chat-doc-01.md`) để bạn đối chiếu nhé.", false),
            ("/attachments/chat/seed-chat-doc-02.json", "Đính kèm file JSON thông số p95 các endpoint chính vừa đo xong.", false),
            ("/attachments/chat/seed-chat-doc-03.txt", "Checklist deploy staging gọn nhẹ team mình đang dùng đây.", false),
            ("/attachments/chat/seed-chat-doc-04.md", "Gửi bản ghi postmortem vụ WebRTC reconnect để mọi người xem trước giờ họp.", false),
            ("/attachments/chat/seed-chat-doc-05.pdf", "Bản PDF tổng hợp kiến trúc & QA MiNet trên Oracle 26ai nè.", false),
            ("/attachments/chat/seed-chat-doc-06.pdf", "File PDF đặc tả API v2 mình vừa xuất, bạn ngó giúp phần phân trang nhé.", false)
        };

        internal static readonly (string Angle, string ExtraTags)[] RepoShareAngles =
        {
            ("Chiều nay ngồi đọc source code của {0}, cách họ tổ chức pipeline xử lý request và bắt lỗi rất đáng học hỏi.", "#chiase #cleancode"),
            ("Mới chuyển một service nội bộ sang {0}. Cấu hình mất nửa buổi mà thời gian chạy CI giảm thấy rõ.", "#congnghe #toiuu"),
            ("Bạn nào đang làm đồ án chuyên ngành hoặc build sản phẩm thực tế quý này thì {0} vẫn là repo cực đáng tham khảo.", "#doan #tailieu"),
            ("So sánh 3 thư viện xong tụi mình chốt dùng {0} — phần tài liệu và hướng dẫn migrate viết quá kỹ.", "#kinhnghiem #chiase"),
            ("Team mới áp dụng {0} sprint vừa rồi, giảm được gần một nửa code rườm rà. Nhớ chỉnh timeout mặc định khi đóng gói Docker nhé.", "#devops #laptrinh"),
            ("Muốn học tư duy thiết kế kiến trúc chuẩn chỉnh thì cứ vào đọc các PR gần đây của {0}, rất nhiều bài học thực tế.", "#hethong #hoctap"),
            ("Benchmark thử {0} ở máy cá nhân so với stack cũ — lượng RAM tiêu thụ khi chịu tải cao gọn hơn hẳn.", "#performance #toiuu"),
            ("Chia sẻ lại {0} cho mấy bạn hôm trước hỏi bộ công cụ tụi mình dùng làm template đồ án tốt nghiệp.", "#doan #devviet"),
            ("Quá nể đội ngũ maintainer của {0}, bản cập nhật mới nhất vá đúng 2 lỗi khó chịu mà tụi mình phải lách mấy tháng nay.", "#opensource #congnghe"),
            ("Cuối tuần rảnh ngồi trace thử cách {0} xử lý backpressure và graceful shutdown lúc quá tải.", "#systemdesign #kinhnghiem"),
            ("Xóa được 2 đoạn script tự chế hay lỗi vặt để thay bằng {0}. Đúng là xóa bớt code vẫn là cách refactor sướng nhất.", "#cleancode #fixbug"),
            ("Có ai đang theo dõi roadmap bản mới của {0} không? Thấy mấy cải tiến cho DX nhìn hứa hẹn phết.", "#github #congnghe"),
            ("Lưu gấp {0} vào danh sách đọc cuối tuần — phần ví dụ test tích hợp của họ viết cực kỳ dễ hiểu.", "#testing #hoctap"),
            ("Tích hợp thử {0} vào prototype hôm nay, chạy một phát ăn luôn không phải cấu hình lằng nhằng.", "#laptrinh #chiase"),
            ("Góc khen mã nguồn mở: {0} giải quyết gọn bài toán mà trước giờ team phải tự viết cả nghìn dòng boilerplate.", "#opensource #cleancode"),
            ("Mới mở issue góp ý nhỏ trên {0} mà maintainer phản hồi trong vòng 3 tiếng, cộng đồng quá chất lượng.", "#github #devviet"),
            ("Ai mới bắt đầu tìm hiểu hệ sinh thái này thì cứ clone {0} về đọc thư mục `examples/` là nắm được 70% luồng chạy.", "#hoctap #tailieu"),
            ("Thử đo độ trễ cold-start sau khi đổi qua {0} — kết quả cải thiện rõ rệt trên môi trường container nhỏ.", "#performance #devops"),
            ("Note lại {0} cho anh em làm backend cần xử lý hàng nghìn request đồng thời mà vẫn giữ code gọn gàng.", "#backend #hethong"),
            ("Đọc changelog bản phát hành mới của {0} thấy nhiều tinh chỉnh hiệu năng và vá bảo mật rất đáng nâng cấp sớm.", "#baomat #congnghe"),
            ("Một trong những repo mình mở ra tra cứu nhiều nhất trong năm nay chính là {0}, thiết kế API quá mạch lạc.", "#systemdesign #chiase"),
            ("Thử dùng {0} kết hợp với CI tự động trong dự án cá nhân — giảm hẳn cảnh lỗi lặt vặt khi merge code.", "#testing #devops"),
            ("Cảm giác đọc codebase của {0} như đang đọc sách giáo khoa về lập trình hiện đại vậy, đặt tên biến/hàm cực chuẩn.", "#cleancode #codereview"),
            ("Team mình vừa đưa {0} vào checklist công nghệ chuẩn cho các dịch vụ mới từ quý tới.", "#kinhnghiem #hethong"),
            ("Đừng bỏ qua mục Benchmarks & Architecture trong README của {0} nhé anh em, nhiều góc nhìn trade-off rất hay.", "#performance #systemdesign"),
            ("Vừa bookmark {0} xong thấy hay quá nên share luôn lên feed cho mọi người cùng nghiên cứu.", "#chiase #opensource"),
            ("Lúc làm tính năng realtime và đồng bộ dữ liệu, mình học được rất nhiều mẫu thiết kế an toàn từ {0}.", "#laptrinh #kinhnghiem"),
            ("Đầu tuần khởi động bằng việc đọc kiến trúc của {0} — ai dùng repo này trên production rồi cho mình xin review nhé!", "#devviet #congnghe")
        };

        internal static readonly string[] TechnicalComments =
        {
            "Lưu ý một điểm đánh đổi của `AsSplitQuery()`: dưới mức cô lập Read Committed, nếu có transaction khác ghi chen giữa 2 câu SELECT thì dữ liệu con có thể lệch nhẹ trừ khi bọc trong transaction phù hợp.",
            "Bạn đã đo thử lượng cấp phát bộ nhớ lúc tải cao chưa? Bên mình đổi `.ToList()` trong vòng lặp nóng sang `ArrayPool<T>` giảm được tầm 30% thời gian dừng GC.",
            "Tháng trước team mình cũng dính y chang deadlock này! Sắp xếp thứ tự ID tăng dần trước khi khóa `DBMS_LOCK` là hết hẳn khóa chéo.",
            "Bài viết rất thực tế. Nhưng nếu client gửi request xong bị rớt mạng trước khi nhận HTTP 200 thì sao? Dùng thêm Idempotency Key giúp tránh tạo trùng dữ liệu đấy.",
            "Bạn có so sánh dung lượng index tăng thêm khi đánh composite index nhiều cột không? Với bảng ghi nhiều tụi mình chỉ giữ tối đa 3-4 cột chọn lọc cao thôi.",
            "Truyền `CancellationToken` xuyên suốt đúng là cứu cánh, hồi trước bên mình bị treo đống connection DB chỉ vì user bấm back liên tục lúc đang search.",
            "Bên app Flutter tụi mình kết hợp `RepaintBoundary` với chỉnh `cacheExtent` hợp lý giúp máy Android cấu hình thấp cuộn mượt hơn hẳn.",
            "Cho mình hỏi edge case của keyset pagination: nếu trang Admin cần nhảy thẳng tới trang số 15 thì bạn xử lý sao, hay chỉ dùng keyset cho cuộn vô hạn?",
            "Mẹo thêm cho anh em dùng Docker: nhớ tạo `USER` không phải root ở stage cuối để lỡ có lỗ hổng cũng không bị chiếm quyền hệ thống.",
            "Bên mình test thử RRF hybrid search với cross-encoder reranker — RRF ăn được tầm 85% độ chính xác mà độ trễ lại thấp hơn nhiều.",
            "Đồng ý hai tay chuyện tránh `OFFSET` trên bảng lớn. Có đánh index đi nữa mà `OFFSET 100000` thì DB vẫn phải duyệt bỏ 100 nghìn dòng.",
            "Trường hợp mở 2 tab trình duyệt cùng một tài khoản thì xử lý thế nào bạn? Bên mình phải thêm biến đếm `sessionEpoch` để response đăng xuất cũ không đá nhầm phiên mới.",
            "Kiểm tra magic bytes chuẩn quá! Team mình còn xóa luôn metadata EXIF của ảnh đại diện lúc upload để tránh lộ tọa độ GPS của người dùng.",
            "Trên Oracle 26ai chạy `EXPLAIN PLAN FOR` kèm `DBMS_XPLAN.DISPLAY` rất rõ, nhìn Cost và Index Range Scan biết ngay câu query đang quét bảng hay đi đúng index.",
            "Một lưu ý nhỏ với Oracle: nhớ chú ý giới hạn 1.000 phần tử trong mệnh đề `IN (...)` (`ORA-01795`) khi lọc danh sách ID lớn, chia batch 500 hoặc dùng subquery an toàn hơn nhiều.",
            "Bên Safari tụi mình cũng từng dính lỗi kẹt đèn camera WebRTC! Phải gọi `track.stop()` rồi gán thêm `video.srcObject = null` mới nhả phần cứng hẳn.",
            "Bạn thử chạy Playwright kèm cờ `--repeat-each=20` ở máy cá nhân xem, cách đó bắt mấy test chập chờn trước khi merge cực hiệu quả.",
            "Quá chuẩn vụ `minmax(0, 1fr)`. Hầu hết lỗi tràn khung CSS Grid mình từng sửa đều do `1fr` mặc định tương đương `minmax(auto, 1fr)`.",
            "Nếu dùng khóa single-flight trên Redis, nhớ đặt TTL khóa ngắn hơn HTTP timeout và xóa khóa bằng Lua script so sánh giá trị để không xóa nhầm khóa của request sau.",
            "Với Kubernetes readiness probe, bên mình giữ `/health/live` thật nhẹ không đụng DB, chỉ kiểm tra Oracle/Redis ở `/health/ready` để tránh pod bị restart dây chuyền.",
            "Team mình mới chuyển monorepo từ ESLint + Prettier sang Biome tuần trước — bước lint trên CI tụt từ 48 giây xuống còn chưa tới 2 giây.",
            "Bạn xử lý tương thích ngược thế nào khi app mobile bản cũ chưa kịp cập nhật? Tụi mình giữ nguyên tắc chỉ thêm field mới chứ không đổi tên hay xóa field cũ trong DTO.",
            "Khoan, `flatMapLatest` chỉ bỏ qua kết quả cũ hay hủy luôn socket HTTP đang chạy vậy? Gắn thêm CancelToken của Dio nữa là tiết kiệm băng thông cho server luôn.",
            "Tư duy postmortem rất hay. Mỗi lần gặp sự cố xong viết thêm 1 regression test và thêm ràng buộc DB là hệ thống chắc chắn lên từng ngày.",
            "Tụi mình từng bị lỗi lệch đồng hồ JWT giữa các container cho tới khi chỉnh `ClockSkew = TimeSpan.FromMinutes(1)` và đồng bộ NTP.",
            "Kinh nghiệm HikariCP chuẩn đét. Tắt thêm `spring.jpa.open-in-view=false` còn giúp phát hiện sớm mấy chỗ N+1 query ẩn khi review code.",
            "Chạy `qwen2.5-coder:7b` bản Q4_K_M với context 16k ăn hết bao nhiêu VRAM vậy bạn? Đang tính thử trên con laptop 8GB VRAM ở nhà.",
            "Nhớ kèm header `Vary: Origin` mỗi khi trả về `Access-Control-Allow-Origin` động nhé, không là proxy/CDN cache nhầm CORS giữa các domain đấy.",
            "Cache theo hash file lock trên CI đúng là chân ái, hóa đơn runner tháng đầu tiên của team mình giảm gần 35%.",
            "Trong Rust/Tokio thì chỉ nên dùng `tokio::sync::Mutex` khi tranh chấp rất thấp; tách hẳn sang mô hình actor nhắn tin qua channel sạch hơn nhiều.",
            "Hỏi nhỏ chút: bạn bật `AsNoTracking()` mặc định cho cả DbContext hay chỉ gắn ở từng câu truy vấn đọc? Team mình chọn gắn từng chỗ cho an toàn.",
            "Đánh unique index ghép cặp đúng là cứu tinh cho mấy nút Like/Favorite trên app mobile lúc người dùng bấm liên tiếp 2 cái.",
            "Rất ủng hộ việc gắn nhãn `nit:` hay `blocking:` trong PR. Giảm hẳn cảm giác khó chịu khi review code qua lại giữa các thành viên.",
            "Bạn đã thử benchmark `System.Text.Json` source generator cho mấy DTO này chưa? Bỏ qua reflection giúp container khởi động nhanh hơn tầm 120ms.",
            "Lúc thêm cột `NCLOB` trên Oracle nhớ để ý vụ chuỗi rỗng `\"\"` bị Oracle coi là `NULL`, chuẩn hóa ngay ở setter giúp tránh `ORA-01400` rất gọn.",
            "Bắt lỗi `event.target.closest(...)` quá chuẩn! Gắn listener ở cấp `document` còn giúp nút vẫn chạy bình thường sau khi AJAX thay đổi một phần DOM.",
            "Hay quá, mình lưu lại bài này liền! Đợt tới nâng cấp hệ thống nội bộ chắc chắn sẽ phải dùng tới kỹ thuật này.",
            "Cảm ơn bạn đã chia sẻ số liệu đo thật, đọc mấy bài có p50/p95 cụ thể thấy đáng tin hơn hẳn mấy bài nói lý thuyết suông.",
            "Cho mình hỏi thêm: lúc test tải cao với hơn 400 user đồng thời thì connection pool bạn cấu hình tối đa bao nhiêu là vừa?",
            "Mình vừa áp dụng thử mẹo này vào đồ án môn học, thời gian phản hồi trang Feed giảm hẳn hơn một nửa luôn!",
            "Chuẩn bài luôn, tách biệt rõ tầng Controller — Service — DbContext giúp viết integration test dễ hơn rất nhiều.",
            "Điểm cộng lớn là vẫn giữ được code ngắn gọn dễ đọc, không bị over-engineer bằng hàng tá lớp wrapper thừa thãi.",
            "Bên team mình còn gắn thêm middleware chặn truy cập trực tiếp file chat từ người ngoài phòng, an toàn hơn hẳn để static file trần.",
            "Bổ sung thêm góc nhìn UX: khi đổi qua Dark Mode nhớ kiểm tra lại độ tương phản của badge pastel và tooltip nữa nhé, hay bị chìm chữ lắm.",
            "Mình thích cách dùng `<dialog>` native của trình duyệt — vừa nhẹ không cần thư viện ngoài vừa hỗ trợ sẵn phím Escape và focus trap.",
            "Case này hồi trước mình cũng mất cả ngày mới phát hiện ra trên Flutter Web vì service worker cache mất bản `main.dart.js` cũ.",
            "Gợi ý hay! Nếu kết hợp thêm tìm kiếm không phân biệt hoa thường bằng `.ToLower().Contains(...)` thì chạy sang Oracle cũng không bị lệch kết quả.",
            "Rất đồng tình, nhiều bạn mới làm cứ ham tách 6-7 microservice trong khi 1 Modular Monolith chuẩn chỉ đã gánh thoải mái vài chục nghìn user.",
            "Repo này mình dùng từ năm ngoái tới giờ, công nhận cộng đồng maintainer phản hồi issue nhanh và tài liệu cực kỳ chỉn chu.",
            "Bạn có gặp vấn đề gì với UTF-8 tiếng Việt khi đẩy dữ liệu lớn vào `NCLOB` không? Mình test trên Oracle 26ai Free thấy lưu tiếng Việt có dấu mượt lắm.",
            "Thử kiểm tra lại `SecurityStamp` mỗi khi đổi mật khẩu hoặc khóa tài khoản nhé, tránh trường hợp JWT cũ vẫn gọi được API trong 15 phút còn lại.",
            "Tuyệt vời! Team mình cũng áp dụng quy tắc không bao giờ cache mã lỗi 403/429 của bên thứ 3 để hệ thống tự hồi phục ngay khi hết giới hạn.",
            "Mình từng dính lỗi CORS preflight `OPTIONS` trả 500 vì đặt 2 action cùng route chỉ khác `[Consumes]`. Gộp thành 1 action sạch sẽ hơn hẳn.",
            "Đoàn chuẩn! Trên màn hình 390px chỉ cần một phần tử con bị quá rộng là cả trang trượt ngang, soi DevTools sớm đỡ sửa dây chuyền.",
            "Tiện cho mình hỏi bạn dùng công cụ nào để tạo schema test cô lập cho mỗi class xUnit vậy? Chạy song song mà dọn sạch không để rác DB nhìn mê thật.",
            "Cách xử lý multi-story progress bar theo từng tác giả nhìn chuyên nghiệp giống các mạng xã hội lớn luôn, chi tiết nhỏ mà nâng tầm UX rõ rệt.",
            "Một mẹo nhỏ khi test SignalR trên cùng localhost giữa Web MVC và Flutter Web: nhớ tách scheme Cookie và Bearer bằng `PolicyScheme` không là dính lỗi 401 ngay.",
            "Cảm ơn góc nhìn rất chân thực! Mình cũng thấy phỏng vấn bằng cách ngồi debug thực tế 30 phút đánh giá tư duy kỹ thuật chuẩn xác hơn nhiều.",
            "Bookmark lại liền để cuối tuần thực hành. Mong bạn ra thêm nhiều bài chia sẻ sâu về hiệu năng và bảo mật kiểu này nhé!",
            "Phần xử lý reconnect chat bằng mốc `afterId` rất thuyết phục, đặc biệt hữu ích khi người dùng đi thang máy bị rớt sóng 4G vài giây."
        };

        internal static readonly string[] CommentLeadIns =
        {
            "", "Góp thêm một ý nhỏ: ", "Chuẩn luôn bạn ơi! ", "Xác nhận nhé: ", "Đọc tới đoạn này thấy quá đúng — ",
            "Bên dự án mình cũng từng gặp: ", "Mình bổ sung thêm góc nhìn thực tế: ", "Quá hay! "
        };

        internal static readonly (string Title, string Welcome, string[] Messages)[] GroupChatScripts =
        {
            ("Hội Backend .NET & Oracle 26ai",
             "Chào mừng đến với Hội Backend .NET & Oracle 26ai — nơi trao đổi ASP.NET Core 10, EF Core, Oracle 26ai Free và tối ưu API.",
             new[] {
                 "Nhắc anh em: trước khi merge nhớ chạy `dotnet build MiNet.sln -c Release` và kiểm tra câu SQL Oracle EF Core sinh ra nhé.",
                 "Vừa nâng cấp dữ liệu lên hơn 1.200 bài viết trên Oracle 26ai Free, p95 của `/api/feed` vẫn giữ dưới 100ms nhờ index chuẩn.",
                 "Lưu ý nhẹ: trên Oracle nhớ chunk danh sách `IN (...)` tối đa 500 phần tử để tránh `ORA-01795` khi hệ thống tăng trưởng lớn.",
                 "Có ai đo thử hiệu năng `ExecuteUpdateAsync` so với load entity lên rồi update khi đánh dấu đã đọc hàng loạt chưa?",
                 "`ExecuteUpdateAsync` bỏ qua bước track vài trăm object vào RAM nên tốc độ xử lý nhanh gấp 4 lần luôn.",
                 "Mình vừa đẩy thêm regression test cho `DBMS_LOCK.REQUEST` re-entrant và tìm kiếm tiếng Việt trên `NCLOB`, pass xanh hết rồi!"
             }),
            ("Team Flutter & Mobile VN",
             "Kênh trao đổi Flutter, Dart, tối ưu giao diện mobile và đồng bộ realtime qua SignalR.",
             new[] {
                 "Toàn bộ 309 bài test widget và tích hợp bên Flutter đều xanh sau khi hoàn thiện Interactive Story Viewer và CallHistorySheet.",
                 "Nhớ luôn kiểm tra `if (!mounted) return;` sau mọi lệnh `await` để không bị crash khi người dùng thoát màn hình sớm.",
                 "`dart analyze` hiện tại sạch bóng `No issues found!` trên toàn bộ thư mục `MiNet.Mobile`.",
                 "Đã chỉnh lại độ tương phản chữ giờ gửi, nút Edit/Delete và trạng thái `Seen` trên bong bóng chat màu xanh cho dễ đọc hơn hẳn.",
                 "Story Viewer giờ hỗ trợ vuốt ngang, phím mũi tên, thanh progress theo từng tác giả và bấm avatar góc mở thẳng Profile luôn.",
                 "Tuần này thử đo thêm FPS của CanvasKit khi cuộn danh sách dài có nhiều ảnh bài viết và code block."
             }),
            ("Cộng đồng Frontend & UI/UX",
             "Chia sẻ về CSS hệ thống, chuẩn Accessibility (WCAG), React/TypeScript và trải nghiệm người dùng.",
             new[] {
                 "Đã thay toàn bộ 7 hộp thoại `confirm()` mặc định của trình duyệt bằng `<dialog id='minet-confirm-dialog'>` tự thiết kế.",
                 "Chú ý file `tailwind.css` build sẵn không có mấy class tự chế như `min-w-[18px]`, các style quan trọng cứ viết thẳng vào `site.css`.",
                 "Kiểm tra giao diện 390px trên điện thoại cho Home, Favorites, Chat và Settings: không còn bị tràn ngang chỗ nào.",
                 "Icon chuông SVG vẽ trực tiếp nhìn sắc nét cả ở chế độ Sáng lẫn Tối mà không phụ thuộc CDN bên ngoài.",
                 "Mới tinh chỉnh xong bảng Top 10 Popular Posts trong Admin Analytics — cột Content tự thu gọn gọn gàng không làm lệch cột Likes.",
                 "Gửi anh em checklist kiểm tra tương phản màu WCAG AA và phím Tab trước khi chốt giao diện."
             }),
            ("AI, RAG & Dữ liệu",
             "Thảo luận về Python, hệ thống RAG, chạy LLM local bằng Ollama và phân tích dữ liệu.",
             new[] {
                 "Thử kết hợp BM25 với vector search trên tài liệu kỹ thuật: độ phủ Recall@5 tăng từ 68% lên 89%.",
                 "Có bạn nào chạy `qwen2.5-coder:7b` local qua Ollama để tóm tắt PR chưa? Tốc độ phản hồi khá ấn tượng.",
                 "Vừa tối ưu lại truy vấn thống kê tăng trưởng 6 tháng trên Oracle, trang Dashboard load mượt dưới 40ms.",
                 "Nhắc nhau luôn log p50/p95/p99 thay vì lấy trung bình cộng khi đánh giá tốc độ LLM hoặc database.",
                 "Mình đang thử đánh giá hallucination của pipeline RAG bằng bộ câu hỏi kiểm chứng tự động trong CI.",
                 "Ai cần script Python benchmark độ trễ API trên tập dữ liệu lớn cứ nhắn trong nhóm mình gửi nhé."
             }),
            ("DevOps, Docker & Hạ tầng",
             "Nơi bàn về Docker, Kubernetes, GitHub Actions CI/CD, Nginx và giám sát hệ thống.",
             new[] {
                 "Đổi sang Alpine + multi-stage build giúp Docker image API tụt từ 410MB xuống còn 118MB.",
                 "Đã trỏ readiness probe của K8s vào `/health/ready` để kiểm tra Oracle sẵn sàng, còn `/health/live` giữ thật gọn.",
                 "Cache gói NuGet và Flutter pub theo hash file lock giúp CI chạy nhanh hơn 60% so với trước.",
                 "Đã kiểm tra lại header `Upgrade` và `Connection` trên Nginx cho cả 3 hub SignalR: `/chatHub`, `/notificationHub`, `/callHub`.",
                 "Mẫu dashboard Prometheus + Grafana theo dõi p95 HTTP và số kết nối WebSocket đang chạy rất ổn định.",
                 "Nhớ kiểm tra dung lượng tablespace USERS trên Oracle định kỳ nếu bật log audit dài ngày nhé mọi người."
             }),
            ("Bảo mật & An toàn thông tin",
             "Trao đổi về OAuth2/PKCE, JWT, CSP headers, kiểm soát truy cập và rà soát chuẩn OWASP.",
             new[] {
                 "PolicyScheme `HubCookieOrBearer` tách biệt hoàn toàn Cookie và JWT Bearer trên 3 SignalR hub khi chạy chung localhost.",
                 "Middleware `PrivateMediaAccessMiddleware` đã chặn triệt để truy cập trái phép vào `/attachments/chat/*` và ảnh bài viết riêng tư.",
                 "Kiểm tra magic bytes của file ảnh upload đã chặn được các file giả mạo phần mở rộng với HTTP 400.",
                 "Nhắc chung: tuyệt đối không đưa JWT key hay mật khẩu Oracle vào `appsettings.json`, chỉ lưu ở `dotnet user-secrets`.",
                 "Cơ chế xóa token push notification đa thiết bị dùng fence SHA-256 kèm khóa `DBMS_LOCK` + `MERGE INTO` trên Oracle.",
                 "Hoàn tất rà soát OWASP: rate limit đăng nhập/upload, lockout đổi mật khẩu sai, chống CSRF và header CSP đều đang bật."
             }),
            ("Rust, C++ & Hệ thống",
             "Kênh dành cho lập trình hệ thống, Tokio async, quản lý bộ nhớ và truyền thông WebRTC.",
             new[] {
                 "Hết hẳn lỗi nghẽn executor Tokio sau khi bỏ `Mutex` dùng chung để chuyển sang truyền tin qua kênh `mpsc`.",
                 "Đã kiểm chứng tắt sạch track camera/mic WebRTC khi cúp máy hoặc đóng tab (`pagehide`).",
                 "Cơ chế giới hạn thời gian giữ kết nối tạm thời khi rớt mạng giúp cuộc gọi tự kết thúc sạch sẽ nếu không có heartbeat.",
                 "Chạy thử Biome (viết bằng Rust) để lint 200 file JS/TS: tốn đúng 180 mili-giây!",
                 "Tip cho anh em C++20: luôn bật ASan và UBSan trên CI để bắt sớm lỗi trỏ vùng nhớ tạm `std::string_view`.",
                 "Ai đang tìm hiểu ICE restart cho WebRTC qua mạng 4G/NAT thì cuối tuần tụi mình làm buổi chia sẻ nhỏ nhé."
             }),
            ("QA Automation & Kiểm thử",
             "Chia sẻ kinh nghiệm viết xUnit, Playwright E2E, Flutter test và kiểm tra hồi quy trước khi phát hành.",
             new[] {
                 "Mọi PR đều kiểm tra đủ 401 khi chưa đăng nhập, 403 khi sai chủ sở hữu và đối chiếu trực tiếp dữ liệu Oracle.",
                 "Xóa sạch các lệnh chờ cứng `sleep` trong Playwright giúp 10 lần chạy liên tiếp pass cả 10 không chập chờn.",
                 "Mỗi class test dùng một schema Oracle tạm `MINET_TEST_*` riêng nên chạy song song không bao giờ đụng migration.",
                 "Hôm nay vừa chạy kiểm tra tải với bộ dữ liệu gấp 4 lần trên cả Web MVC và Flutter Web — 0 console error!",
                 "Nhớ dọn dẹp refresh token test và các file rác trong `wwwroot` sau khi chạy kiểm thử thủ công nhé.",
                 "Bộ 223 backend Oracle tests + 178 Web JS tests + 309 Flutter tests chạy xanh hoàn toàn sau lần sửa cuối."
             }),
            ("Mã nguồn mở & Công cụ Dev",
             "Chia sẻ các repo GitHub hay ho, công cụ CLI mới và kinh nghiệm đóng góp Open Source.",
             new[] {
                 "Thuật toán Rising Fast tính sao tăng theo ngày tuổi giúp tìm được nhiều dự án mới cực chất trên Explore.",
                 "Vừa share `microsoft/playwright` và `oven-sh/bun` lên feed, nút bookmark repo lưu lại xem sau rất tiện.",
                 "Không bao giờ cache response lỗi 403/429 từ GitHub API để hệ thống tự phục hồi ngay khi hết giới hạn.",
                 "Worker Weekly Digest gom ngôn ngữ lập trình của user theo từng batch để gợi ý repo đúng gu từng người.",
                 "Đã đồng bộ avatar thật của từng tổ chức GitHub cho toàn bộ hơn 170 repo nổi bật trong hệ thống.",
                 "Anh em có tool CLI hoặc thư viện mã nguồn mở nào hay cứ thả link vào đây nhé!"
             }),
            ("Hội Đồ Án Tốt Nghiệp IT",
             "Hỗ trợ thiết kế kiến trúc, viết báo cáo, chuẩn bị slide và rehearsal demo bảo vệ đồ án.",
             new[] {
                 "Mẹo nhỏ khi đi bảo vệ đồ án: luôn chuẩn bị sẵn dữ liệu mẫu tự nhiên, đa dạng ảnh và kịch bản demo 10 phút mượt mà.",
                 "Đừng để tài khoản demo mặc định trống trơn nhé — giám thị đăng nhập vào thấy ngay Feed, Stories, Chat, Friends đầy đặn sẽ ghi điểm lớn.",
                 "Nhớ kiểm tra cả chế độ Dark Mode, màn hình mobile 390px và các trang quản trị Admin trước buổi chấm.",
                 "Có ai cần review sơ đồ ERD và Sequence Diagram cho phần báo cáo không? Gửi lên đây mọi người góp ý cho.",
                 "Nhớ chuẩn bị sẵn câu trả lời cho các câu hỏi khó như bảo mật JWT, phân trang cursor, xử lý tranh chấp khóa DB và mở rộng hệ thống.",
                 "Chúc anh em khóa này bảo vệ đồ án đạt điểm tối đa hết nhé!"
             }),
            ("Kiến trúc Hệ thống & System Design",
             "Phân tích trade-off giữa Modular Monolith, Microservices, Caching, Queue và High Availability.",
             new[] {
                 "Bài toán kinh điển: khi nào thì một ứng dụng mạng xã hội mới thực sự cần Redis backplane cho SignalR?",
                 "Chừng nào chạy 1 node thì `IMemoryCache` + `ConcurrentDictionary` vừa đơn giản vừa ít lỗi vận hành nhất.",
                 "Khi scale ngang nhiều instance thì bắt buộc tách session tracker, OAuth code store và SignalR backplane ra Redis.",
                 "Đừng quên thiết kế Idempotency cho các thao tác Like, Bookmark, gửi tin nhắn và đăng ký thiết bị push.",
                 "Hôm nay đọc lại bài phân tích về fan-out on write vs fan-out on read cho News Feed thấy rất mở mang.",
                 "Cuối tuần này nhóm mình làm mini-workshop thiết kế hệ thống Chat hỗ trợ 100k kết nối đồng thời nhé."
             }),
            ("Database Tuning & Oracle SQL",
             "Chuyên sâu về thiết kế schema, đánh index, phân tích execution plan, MVCC và tối ưu truy vấn.",
             new[] {
                 "Chuyển từ SQL Server sang Oracle 26ai Free điểm hay nhất là học được cách viết PL/SQL block `FOR UPDATE` và `DBMS_LOCK` cực chuẩn.",
                 "Nhớ kiểm tra loại cột `NCLOB` cho nội dung bài viết/tin nhắn dài trên 2.000 ký tự để không bị lỗi cắt chuỗi.",
                 "Oracle B-tree index tự động bỏ qua các dòng toàn NULL nên không cần filtered index như SQL Server đâu anh em.",
                 "Đánh composite index `(IsDeleted, IsPrivate, DateCreated, Id)` giúp trang Feed 1.200+ bài vẫn trả kết quả trong tích tắc.",
                 "Ai có câu query chậm trên 200ms cứ paste execution plan vào đây cả nhóm cùng mổ xẻ nhé!",
                 "Tụi mình vừa gom batch 500 IDs cho mọi câu truy vấn `Contains` để đảm bảo mở rộng lên hàng chục nghìn user vẫn chạy êm."
             }),
            ("Go & Cloud Native VN",
             "Cộng đồng lập trình Golang, gRPC, Docker, Kubernetes và công cụ hạ tầng hiện đại.",
             new[] {
                 "Có anh em nào đã nâng lên Go mới nhất thử cải tiến garbage collector chưa? Độ trễ tail latency giảm thấy rõ.",
                 "Mẹo nhỏ với `context.WithTimeout`: luôn nhớ `defer cancel()` ngay sau khi tạo để tránh rò rỉ timer.",
                 "Thư viện `errgroup` kết hợp giới hạn concurrency `SetLimit` giúp viết crawler hay worker batch cực kỳ gọn.",
                 "Bên mình vừa thay một service ETL cũ sang Go, mức tiêu thụ RAM giảm từ 1.2GB xuống còn 95MB.",
                 "Nhớ gắn `GOMEMLIMIT` khi chạy container Go trên Kubernetes để tránh bị OOMKilled bất ngờ lúc traffic tăng đột biến.",
                 "Cuối tháng có meetup Go Cloud Native ở Sài Gòn và Hà Nội, anh em nào đi điểm danh nhé!"
             }),
            ("Java & Spring Boot Enterprise",
             "Trao đổi về Java 21+ Virtual Threads, Spring Boot 3, JPA/Hibernate, Kafka và hệ thống tài chính.",
             new[] {
                 "Virtual Threads giúp mấy service gọi nhiều REST API bên ngoài tăng thông lượng gấp 3 lần mà không cần đổi sang WebFlux phức tạp.",
                 "Nhắc nhẹ anh em JPA: kiểm tra kỹ `FetchType.LAZY` và tắt `open-in-view` để tránh bắn hàng trăm câu SQL ẩn ngoài ý muốn.",
                 "Khi dùng Kafka consumer nhớ thiết kế Dead Letter Topic (DLT) và chiến lược retry lùi dần (exponential backoff).",
                 "HikariCP cấu hình pool size quá to chưa chắc đã nhanh hơn — công thức `cores * 2 + effective_spindle` vẫn rất chuẩn.",
                 "Team mình vừa dùng Testcontainers chạy integration test với Oracle Free container, chuẩn xác hơn H2 in-memory rất nhiều.",
                 "Có ai đang migrate từ Spring Security 5 lên 6 gặp vướng chỗ Lambda DSL không? Cứ hỏi ở đây nhé."
             }),
            ("Android Kotlin & Jetpack Compose",
             "Thảo luận Kotlin Coroutines, Flow, Jetpack Compose, tối ưu pin và kích thước APK.",
             new[] {
                 "Compose Compiler stability metrics giúp mình phát hiện ngay 4 composable bị recomposition liên tục khi cuộn danh sách.",
                 "Nhớ cấu hình R8 shrinkResources cho bản release — APK của team mình giảm từ 48MB xuống còn 19MB.",
                 "Dùng `StateFlow` cho UI state và `SharedFlow` (hoặc Channel) cho các sự kiện dùng 1 lần như snackbar/navigation rất sạch.",
                 "Trên Android 13+ nhớ xin quyền `POST_NOTIFICATIONS` đúng ngữ cảnh trước khi đăng ký FCM token nhé anh em.",
                 "Deep link App Links cần file `assetlinks.json` chuẩn SHA-256 fingerprint của keystore release mới mở thẳng app được.",
                 "Ai có mẹo cấu hình Gradle build nhanh hơn trên máy Windows 16GB RAM chia sẻ với mình nhé."
             }),
            ("iOS Swift & SwiftUI Builders",
             "Kênh chia sẻ Swift Concurrency, SwiftUI, Instruments profiling và quy trình duyệt App Store.",
             new[] {
                 "Instruments Time Profiler chỉ ra ngay chỗ parse ngày tháng tạo `DateFormatter` mới trong từng cell làm tụt khung hình.",
                 "Chuyển các tác vụ decode JSON lớn sang actor nền thay vì `@MainActor` giúp màn hình cuộn 120Hz mượt như lụa.",
                 "Nhớ khai báo đầy đủ Privacy Manifest và chuỗi mô tả quyền Camera/Photo Library trong `Info.plist` trước khi gửi TestFlight.",
                 "Swift Testing macro `#expect` viết test gọn và thông báo lỗi khi fail dễ đọc hơn XCTest cũ nhiều.",
                 "Với app gọi WebRTC trên iOS nhớ xử lý audio session route change khi người dùng chuyển giữa loa ngoài và AirPods.",
                 "Anh em đang dùng kiến trúc nào cho SwiftUI quy mô vừa: MVVM thuần hay TCA?"
             }),
            ("TypeScript, React & Next.js VN",
             "Trao đổi về TypeScript type-level, React 19, Next.js App Router, Vite và tối ưu bundle.",
             new[] {
                 "Xóa bớt các `useEffect` đồng bộ state dư thừa giúp code dễ đọc hơn hẳn và hết sạch lỗi render 2 lần.",
                 "React Compiler giúp tự động memo hóa khá thông minh, đỡ phải rải `useMemo`/`useCallback` khắp nơi.",
                 "Phân tích bundle bằng visualizer mới thấy lỡ import cả thư viện icon nặng 400KB chỉ để dùng đúng 3 icon.",
                 "Với search autocomplete cứ dùng `AbortController` kết hợp debounce 250ms là siêu mượt và không bị kết quả cũ ghi đè.",
                 "Strict TypeScript (`noUncheckedIndexedAccess`) bắt được cả đống lỗi `undefined` tiềm ẩn ngay lúc viết code.",
                 "Mọi người thích dùng Vitest hay Playwright Component Testing cho các component phức tạp?"
             }),
            ("Python, FastAPI & Data Engineering",
             "Nơi giao lưu về Python hiện đại (`uv`, `ruff`, Pydantic v2), FastAPI, DuckDB và xử lý dữ liệu.",
             new[] {
                 "Chuyển sang `uv` quản lý môi trường ảo và gói phụ thuộc nhanh đến mức cứ tưởng nó chưa chạy xong!",
                 "Pydantic v2 viết lõi bằng Rust nên tốc độ validate payload JSON lớn nhanh hơn bản v1 hơn chục lần.",
                 "DuckDB đọc thẳng file Parquet 2GB ngay trên laptop trong chưa tới 1 giây — quá tiện cho bước khám phá dữ liệu.",
                 "Trong FastAPI nhớ đừng chạy hàm đồng bộ chặn I/O trực tiếp trong `async def` kẻo đứng cả event loop nhé.",
                 "Ruff thay cùng lúc Flake8, isort và Black mà chạy chỉ vài chục mili-giây cho cả repo lớn.",
                 "Anh em làm Data có hay kết hợp dbt với Postgres/Oracle cho lớp transformation không?"
             }),
            ("WebRTC & Realtime Streaming",
             "Chuyên sâu về Signaling, STUN/TURN, ICE candidates, MediaStream và độ trễ thấp.",
             new[] {
                 "Luôn gửi ICE candidates qua kênh signaling có kiểm tra phiên hợp lệ và không bao giờ lưu SDP/ICE thô vào log.",
                 "Lúc người dùng đóng tab đột ngột, sự kiện `pagehide` giúp gửi tín hiệu kết thúc và tắt đèn camera kịp thời.",
                 "Test gọi nội mạng chỉ cần STUN là thông, nhưng ra mạng 4G/NAT đối xứng thì bắt buộc phải dựng TURN server (coturn).",
                 "Cơ chế lease kết nối tạm thời + heartbeat 5 giây giúp cuộc gọi sống sót qua mấy cú rớt Wi-Fi ngắn cực mượt.",
                 "Nhớ giới hạn bitrate video thích ứng khi mạng yếu để ưu tiên giữ âm thanh rõ ràng không bị méo tiếng.",
                 "Ai đang test WebRTC giữa trình duyệt Web và app Flutter Mobile có thể tham khảo bộ signaling chuẩn của nhóm."
             }),
            ("Luyện Phỏng Vấn & Sự Nghiệp IT",
             "Chia sẻ kinh nghiệm CV, live coding, System Design interview và lộ trình phát triển kỹ sư phần mềm.",
             new[] {
                 "Khi trình bày dự án trong CV, hãy nêu rõ vấn đề, giải pháp kỹ thuật và con số đo được (ví dụ giảm p95 từ 480ms xuống 65ms).",
                 "Đừng chỉ học thuộc giải thuật — khả năng đọc hiểu codebase có sẵn, viết test và debug bình tĩnh mới là điểm ăn tiền lớn.",
                 "Lúc phỏng vấn System Design, hãy hỏi rõ yêu cầu phi chức năng (lưu lượng, độ trễ, độ nhất quán) trước khi vẽ sơ đồ.",
                 "Kinh nghiệm nhận offer tốt: luôn giữ một repo đồ án hoặc dự án cá nhân chạy thật được, sạch cảnh báo và có README rõ ràng.",
                 "Anh em junior đừng ngại hỏi trong code review, nhưng trước khi hỏi hãy ghi rõ mình đã thử những hướng nào rồi nhé.",
                 "Cuối tuần nhóm có buổi mock interview System Design 45 phút, ai muốn đăng ký làm ứng viên thử sức không?"
             }),
            ("Clean Code & Refactoring Lab",
             "Cùng nhau mổ xẻ các đoạn code khó đọc, thảo luận cách tách hàm, giảm nợ kỹ thuật an toàn.",
             new[] {
                 "Nguyên tắc vàng khi refactor: luôn viết characterization test khóa hành vi hiện tại trước rồi mới bắt đầu sửa cấu trúc.",
                 "Đừng tạo lớp abstraction hay interface chỉ có đúng 1 implementation mà không có nhu cầu mock/thay thế rõ ràng.",
                 "Tách early return giúp giảm 4 tầng `if` lồng nhau xuống còn 1 mạch đọc thẳng từ trên xuống dưới, sướng mắt hẳn.",
                 "Xóa code chết, ảnh upload mồ côi và thư mục tạm lâu ngày là cách nhanh nhất để repo nhẹ và dễ bảo trì.",
                 "Đặt tên biến thể hiện rõ đơn vị như `timeoutSeconds` hay `maxUploadBytes` cứu được biết bao nhiêu lỗi nhầm đơn vị.",
                 "Comment nên giải thích *tại sao* phải làm vậy (trade-off, bug của nền tảng), chứ đừng dịch lại từng dòng code hiển nhiên."
             }),
            ("CSS, Accessibility & Responsive",
             "Tối ưu trải nghiệm người dùng trên mọi kích thước màn hình từ 360px mobile tới màn hình ultrawide.",
             new[] {
                 "Kiểm tra bằng phím `Tab` toàn bộ trang đăng nhập, modal tạo bài viết và thanh điều hướng giúp phát hiện ngay lỗi bẫy focus.",
                 "Mọi nút chỉ có icon (như nút chuông, nút đổi theme, nút đóng modal) đều phải có `aria-label` rõ ràng.",
                 "Ảnh avatar nên khóa `aspect-ratio: 1/1` và `object-fit: cover` để không bao giờ bị méo dù ảnh gốc là hình chữ nhật.",
                 "Dark Mode không nên dùng nền đen tuyền `#000` với chữ trắng `#fff` quá gắt; tông slate `#0d1117` / `#161b22` dịu mắt hơn nhiều.",
                 "Dùng `clamp()` cho kích thước font và ô nhập liệu giúp giao diện tự co giãn mượt mà không cần viết hàng chục media query.",
                 "Nhớ kiểm tra độ tương phản trên cả trạng thái `:hover`, `:focus-visible` và các badge thông báo màu nhạt nhé!"
             }),
            ("SignalR, WebSockets & Event-Driven",
             "Trao đổi về truyền tin thời gian thực, backpressure, reconnect an toàn và đồng bộ đa thiết bị.",
             new[] {
                 "Nguyên tắc sống còn của app realtime: WebSocket chỉ là kênh đẩy tín hiệu nhanh, nguồn sự thật vẫn phải đồng bộ lại qua REST cursor.",
                 "Khi thu hồi phiên hoặc khóa tài khoản, nhớ ngắt luôn kết nối SignalR đang mở thay vì chỉ chờ token hết hạn.",
                 "Tránh gửi payload quá lớn qua hub — chỉ đẩy thông tin gọn hoặc ID để client tự đồng bộ khi cần.",
                 "Nhớ gộp tin nhắn realtime với dữ liệu tải từ API theo `Map<id, message>` để không bao giờ hiện trùng 2 bong bóng giống nhau.",
                 "Test kịch bản rớt mạng rồi gửi tin nhắn khi offline giúp phát hiện rất nhiều lỗi kẹt nút Send ở phía client.",
                 "Gắn monotonic read cursor (`LastReadMessageId`) giúp trạng thái đã đọc không bao giờ bị giật lùi khi nhận response trễ."
             }),
            ("Linux, Terminal & Productivity",
             "Mẹo dùng shell, Git nâng cao, tmux, automation script và tối ưu quy trình làm việc hàng ngày.",
             new[] {
                 "Dùng `git bisect` tìm commit gây regression trong repo 500 commit chỉ mất khoảng 9 bước kiểm tra thay vì mò tay cả buổi.",
                 "Viết vài alias ngắn cho Git và script kiểm tra sức khỏe dịch vụ giúp tiết kiệm hàng chục phút mỗi ngày.",
                 "Tập thói quen đọc `git diff --stat` trước khi commit để không bao giờ đẩy nhầm file tạm hay file bí mật lên remote.",
                 "Terminal sạch, log có cấu trúc JSON và lịch sử lệnh tìm kiếm nhanh là vũ khí bí mật của dân backend.",
                 "Ai dùng Windows mà chạy nhiều công cụ CLI nhớ giữ đường dẫn workspace không dấu để tránh lỗi lệch UTF-8 từ một số trình build.",
                 "Chia sẻ bộ dotfiles và extension VS Code nhẹ máy nhất của mọi người vào đây nhé!"
             }),
            ("SaaS Indie & Product Builders VN",
             "Nơi các dev tự xây sản phẩm, tìm người dùng đầu tiên, tối ưu chi phí vận hành và chia sẻ bài học.",
             new[] {
                 "MVP thành công không phải bản có 50 tính năng nửa vời — mà là bản có 5 tính năng cốt lõi chạy cực kỳ mượt và không lỗi vặt.",
                 "Theo dõi 10 người dùng thật thao tác lần đầu trên sản phẩm giúp phát hiện nhiều vấn đề UX hơn cả tuần ngồi tự đoán.",
                 "Giữ hạ tầng gọn nhẹ trong giai đoạn đầu: 1 server tốt + 1 database khỏe gánh được lượng người dùng lớn hơn bạn nghĩ nhiều.",
                 "Tự động backup database hằng ngày và test thử việc khôi phục (restore) định kỳ — backup chưa từng restore coi như chưa có.",
                 "Nhật ký cập nhật sản phẩm rõ ràng giúp người dùng cảm nhận dự án đang được chăm chút nghiêm túc mỗi tuần.",
                 "Anh em đang ấp ủ sản phẩm phụ (side project) nào khoe nhẹ cho cộng đồng góp ý với!"
             }),
            ("GraphQL, REST & API Design",
             "Chuẩn hóa hợp đồng API, RFC 7807 ProblemDetails, phân trang, versioning và tài liệu OpenAPI.",
             new[] {
                 "Trả lỗi API theo chuẩn `application/problem+json` (RFC 7807) giúp cả Web và Flutter parse thông báo lỗi đồng nhất cực sướng.",
                 "Thống nhất trả đường dẫn media dạng tương đối (`/images/...`) để đổi domain staging/production không làm hỏng toàn bộ ảnh cũ.",
                 "Luôn kiểm tra quyền sở hữu tài nguyên (403) và phân biệt rõ với chưa đăng nhập (401) hay không tồn tại (404).",
                 "Đặt giới hạn kích thước request upload và giới hạn `take` tối đa (ví dụ 50) ở mọi endpoint phân trang để chống quá tải bộ nhớ.",
                 "Không bao giờ trả trực tiếp Entity của ORM ra JSON — luôn map sang DTO tường minh để tránh rò rỉ trường nhạy cảm.",
                 "Viết contract test khóa chặt tên field JSON giúp backend và mobile không bao giờ bị vỡ tương thích lúc nâng cấp."
             }),
            ("Cloud Cost & Observability",
             "Theo dõi log có cấu trúc, distributed tracing, tối ưu chi phí băng thông và tài nguyên đám mây.",
             new[] {
                 "Gắn `CorrelationId` cho từng request giúp lần dấu một lỗi từ app mobile qua API tới tận câu SQL trong vòng 10 giây.",
                 "Cảnh báo (alert) chỉ nên kêu khi ảnh hưởng người dùng thật, tránh cảnh báo nhiễu khiến cả team quen tay bấm tắt.",
                 "Bật nén gzip/brotli cho response JSON và đặt cache hợp lý cho tài nguyên tĩnh giảm tới 65% chi phí băng thông.",
                 "Lưu ý tách log bảo mật và audit log quản trị (ai khóa user nào, duyệt report nào, lúc mấy giờ) để dễ truy vết.",
                 "Đo lại thời gian phản hồi p95 sau mỗi đợt nâng dữ liệu lên gấp 4 lần là cách tốt nhất phát hiện query thiếu index.",
                 "Mọi người đang dùng stack observability nào thấy tiết kiệm RAM nhất cho dự án cỡ vừa?"
             }),
            ("Game Dev, Đồ họa & WebGL",
             "Góc nhỏ cho anh em mê Canvas, Shader, Unity C#, tối ưu vòng lặp khung hình và toán đồ họa.",
             new[] {
                 "Tư duy quản lý vòng đời frame và object pooling trong làm game áp dụng sang tối ưu ứng dụng Flutter hiệu quả bất ngờ.",
                 "Kiểm tra draw call và tránh cấp phát rác mỗi frame giúp giữ ổn định 60fps ngay cả trên thiết bị tầm trung.",
                 "Thử viết vài hiệu ứng chuyển cảnh nhẹ bằng CSS transition thuần thay vì kéo cả thư viện animation nặng về trình duyệt.",
                 "Có bạn nào dùng C# làm cả backend .NET lẫn game Unity không? Chuyển qua lại cùng một ngôn ngữ thấy đã lắm.",
                 "Chia sẻ mấy tài nguyên học toán vector và shader miễn phí cực dễ hiểu cho người mới bắt đầu.",
                 "Cuối tuần làm mini game jam nội bộ 48 giờ chắc vui lắm đây!"
             }),
            ("Bảo trì Legacy & Migration",
             "Kinh nghiệm nâng cấp framework (.NET 8 -> 10, chuyển đổi DB sang Oracle) mà không làm gián đoạn dịch vụ.",
             new[] {
                 "Bí quyết chuyển đổi hệ quản trị CSDL thành công: viết bộ integration test chạy trên DB đích thật ngay từ ngày đầu.",
                 "Giữ lại lịch sử migration cũ trên đĩa để tham chiếu nhưng tạo baseline migration sạch cho hệ CSDL mới rất gọn gàng.",
                 "Rà soát toàn bộ câu raw SQL, hàm khóa tranh chấp, kiểu dữ liệu chuỗi dài và so sánh hoa/thường trước khi cắt chuyển.",
                 "Nâng cấp lên .NET 10 LTS kèm vá sạch gói NuGet bảo mật giúp giảm hẳn cảnh báo và cải thiện hiệu năng runtime rõ rệt.",
                 "Luôn chạy kiểm chứng end-to-end trên cả Web lẫn App sau migration để chắc chắn không có lỗi âm thầm ở giao diện.",
                 "Cảm giác dọn sạch 0 error và 0 warning sau một đợt đại tu lớn thật sự quá đã!"
             }),
            ("Học Tập & Chia Sẻ Tài Liệu IT",
             "Tổng hợp sách hay, khóa học chất lượng, roadmap tự học và ghi chú kỹ thuật tiếng Việt.",
             new[] {
                 "Cuốn *Designing Data-Intensive Applications* đọc lại lần thứ 3 vẫn thấy thấm thêm nhiều chi tiết về replication và transaction.",
                 "Mẹo tự học công nghệ mới nhanh nhớ nhất: đọc tài liệu chính thức 2 ngày rồi bắt tay làm ngay một tính năng chạy thật.",
                 "Tổng hợp bộ tài liệu nhập môn Oracle 26ai Free cho dân .NET — có sẵn script cấp quyền và ví dụ EF Core.",
                 "Ghi chú kiến trúc và các cạm bẫy đã gặp ngay trong repo giúp người vào sau (hoặc chính mình 3 tháng nữa) tiết kiệm cả tuần.",
                 "Anh em có kênh YouTube hay blog kỹ thuật nào viết sâu về backend và mobile chất lượng giới thiệu nhé!",
                 "Học ít nhưng hiểu sâu bản chất vẫn tốt hơn chạy theo mười framework mới mà không nắm rõ nền tảng."
             }),
            ("Cà Phê Cuối Tuần Dev Việt",
             "Chuyện trò nhẹ nhàng ngoài giờ code: góc làm việc, sách, sức khỏe, cà phê và cân bằng cuộc sống.",
             new[] {
                 "Chúc cả nhà cuối tuần thư giãn nhé! Nhớ đứng dậy vươn vai và uống đủ nước sau mỗi giờ ngồi máy tính.",
                 "Góc hỏi nhẹ: mọi người thích làm việc ở quán cà phê yên tĩnh hay góc bàn ở nhà có 2 màn hình hơn?",
                 "Sáng nay chạy bộ 5km xong về ngồi fix được ngay con bug treo từ tối thứ Sáu — đúng là rời màn hình chút đầu óc sáng hẳn.",
                 "Vừa nâng cấp chiếc ghế công thái học, cảm giác đỡ mỏi lưng rõ rệt sau mấy đợt chạy nước rút deadline.",
                 "Anh em có thói quen nghe nhạc lo-fi, synthwave hay thích im lặng tuyệt đối lúc tập trung viết code?",
                 "Hẹn nhau làm kèo cà phê công nghệ sáng Chủ Nhật giao lưu mấy dự án đang làm nhé!"
             }),
            ("Testing & Performance Lab",
             "Thực hành đo tải, profiling bộ nhớ, viết stress test và kiểm soát độ trễ p95/p99.",
             new[] {
                 "Trước khi tối ưu bất cứ thứ gì, hãy đo và lưu lại baseline — không ít lần tối ưu cảm tính lại làm code chậm thêm.",
                 "Kiểm tra rò rỉ bộ nhớ trên trình duyệt bằng heap snapshot giúp bắt sớm các event listener hoặc observer quên hủy.",
                 "Khi viết benchmark nhớ chạy warm-up vài vòng trước để JIT và connection pool ổn định rồi mới lấy mẫu đo.",
                 "Đừng chỉ test luồng thành công (happy path) — hãy test cả double-click, token hết hạn, rớt mạng và dữ liệu rỗng.",
                 "Bộ test chạy nhanh dưới 2 phút khiến cả team sẵn sàng chạy trước mọi lần commit thay vì bỏ qua.",
                 "Mới chạy xong vòng kiểm thử tải trên tập 402 user + 1.200+ post: tất cả endpoint trọng yếu đều đạt p95 xanh mướt!"
             }),
            ("Mobile Push, Auth & Deep Links",
             "Chuyên đề xác thực di động: OAuth2 PKCE, Refresh Token rotation, FCM push và Universal/App Links.",
             new[] {
                 "Refresh Token Rotation kèm phát hiện replay giúp thu hồi toàn bộ phiên ngay lập tức nếu token cũ bị đánh cắp dùng lại.",
                 "Nhớ kiểm tra `state` ngẫu nhiên trên cả bước khởi tạo lẫn bước đổi mã OAuth để chặn tấn công CSRF.",
                 "Khi đổi URL server trong ứng dụng mobile nhớ xóa sạch token cũ và PKCE state đang chờ để tránh rò rỉ chéo môi trường.",
                 "Trên Flutter dùng `app_links` 7.x chỉ cần lắng nghe `uriLinkStream`, tránh gọi kép `getInitialLink()` làm tiêu thụ trùng mã PKCE.",
                 "Single-flight refresh interceptor trên Dio đảm bảo 5 request bị 401 cùng lúc chỉ gọi `/api/auth/refresh` đúng 1 lần.",
                 "Ai đang cấu hình Firebase Cloud Messaging HTTP v1 trên .NET mà không muốn kéo thêm SDK nặng có thể dùng RSA ký JWT thuần rất gọn."
             }),
            ("Code Review & Engineering Culture",
             "Xây dựng văn hóa review code văn minh, PR gọn gàng và quy trình hợp tác hiệu quả trong nhóm.",
             new[] {
                 "Một PR lý tưởng nên nhỏ gọn, tập trung đúng một mục tiêu và có sẵn mô tả cách kiểm chứng thực tế.",
                 "Khi góp ý trong PR, hãy bàn về đoạn code chứ không phán xét người viết — không khí team sẽ tích cực hơn rất nhiều.",
                 "Khen ngợi một đoạn xử lý edge case tinh tế trong PR cũng quan trọng không kém việc chỉ ra lỗi.",
                 "Tự review diff của chính mình một lượt trên GitHub trước khi tag đồng đội giúp bắt được hơn nửa các lỗi nhỏ.",
                 "Gắn nhãn rõ đâu là góp ý bắt buộc sửa và đâu là gợi ý tham khảo giúp người làm không bị ngợp khi nhận nhiều comment.",
                 "Đồng bộ tài liệu kiến trúc ngay sau khi hoàn thành tính năng lớn là thói quen cực kỳ đáng quý của đội ngũ chuyên nghiệp."
             }),
            ("Sinh Viên CNTT & Thực Tập",
             "Giải đáp thắc mắc học tập, chọn chuyên ngành, chuẩn bị thực tập và kỹ năng làm việc nhóm.",
             new[] {
                 "Các bạn năm 3-4 nên làm thật tốt 1-2 đồ án hoàn chỉnh có cả backend, database chuẩn, API và client thay vì làm nhiều bài sơ sài.",
                 "Tập dùng Git nhánh con, viết commit rõ ràng và tạo Pull Request ngay từ lúc làm bài tập nhóm trên trường nhé.",
                 "Đừng sợ lỗi đỏ khi biên dịch hay exception — tập thói quen đọc kỹ stack trace là kỹ năng quan trọng bậc nhất.",
                 "Hiểu rõ HTTP status code (200, 201, 204, 400, 401, 403, 404, 409, 429, 500) giúp bạn trao đổi cực mượt giữa backend và frontend.",
                 "Khi hỏi bài hoặc nhờ fix bug, hãy đưa kèm log lỗi và các bước tái hiện để anh chị hỗ trợ nhanh nhất nhé!",
                 "Nhóm luôn chào đón các bạn sinh viên muốn tìm hiểu sâu về .NET, Oracle, Flutter và kiểm thử tự động."
             }),
            ("Hội Yêu Thích MiNet Community",
             "Kênh góp ý tính năng, báo lỗi giao diện và đồng hành phát triển mạng xã hội lập trình viên MiNet.",
             new[] {
                 "Chào mừng mọi người tới với MiNet — nơi lập trình viên chia sẻ đoạn mã, kho lưu trữ GitHub, story và trò chuyện realtime!",
                 "Tính năng lọc Feed theo ngôn ngữ lập trình kết hợp tìm kiếm hashtag giúp tìm bài viết kỹ thuật nhanh hơn rất nhiều.",
                 "Trang Explore có cả chế độ `Most stars` lẫn `Rising fast` và hiển thị xem có bao nhiêu bạn bè trong mạng đã chia sẻ repo đó.",
                 "Mình rất thích tính năng gọi âm thanh/video 1:1 kèm lịch sử cuộc gọi trực tiếp ngay trong khung chat.",
                 "Nếu phát hiện chỗ nào giao diện chưa cân đối ở Dark Mode hoặc mobile, mọi người cứ báo ngay trong nhóm để team xử lý liền nhé!",
                 "Cảm ơn cộng đồng hơn 400 lập trình viên đã đóng góp bài viết, bình luận và tài nguyên cực kỳ chất lượng cho MiNet!"
             })
        };
    }
}
