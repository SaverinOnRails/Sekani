open System
open SekaniUI
open Sekani.EditorCore.Config

type Arguments =
    {
        installGrammar: string list option
        file: string option
    }


let rec getGrams (args: string list) result =
    match args with
    | head :: tail when not (head.StartsWith "--") -> getGrams tail (head :: result)
    | _ -> Ok(result |> List.rev)

let rec parseArgs args parsed =
    match args with
    | "--install-grammar" :: tail ->
        match getGrams tail [] with
        | Ok [] -> Error "Missing value for --install-grammar"
        | Ok grams ->
            parseArgs
                (tail |> List.skip grams.Length)
                { parsed with
                    installGrammar = Some grams
                }
        | Error message -> Error message

    | file :: tail when not (file.StartsWith "--") ->
        match parsed.file with
        | None -> parseArgs tail { parsed with file = Some file }
        | Some _ -> Error "Only one input file is allowed"

    | [] -> Ok parsed

    | arg :: _ -> Error $"Unknown argument: {arg}"

let tryInstallGrammer grammar (config: ConfigManager) =
    task {
        let! result = config.FetchAndInstallGrammarAsync grammar

        match result.Value with
        | :? GrammarError as err -> printfn $"{err.Message}"
        | _ -> printfn $"Grammar for {grammar} installed succesfully"
    }

[<EntryPoint; STAThread>]
let main args =
    let parsed =
        match
            args
            |> Array.toList
            |> fun args -> parseArgs args { installGrammar = None; file = None }
        with
        | Ok sm -> sm
        | Error message -> failwith message

    match parsed with
    | p when p.installGrammar.IsSome ->
        let grams = p.installGrammar.Value
        let config = new ConfigManager()

        grams
        |> List.iter (fun g ->
            Console.WriteLine $"Installing grammar for {g}"
            (tryInstallGrammer g config).GetAwaiter().GetResult())

        0
    | p when p.file.IsSome -> Program.Start(args, p.file.Value)
    | _ -> Program.Start(args, null)
