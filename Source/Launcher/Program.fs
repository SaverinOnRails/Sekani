open System
open SekaniUI

type Arguments =
    {
        installGrammar: string option
        file: string option
    }

let rec parseArgs args parsed =
    match args with
    | "--install-grammar" :: value :: tail ->
        parseArgs
            tail
            { parsed with
                installGrammar = Some value
            }
    | [ "--install-grammar" ] -> Error "Missing value for --install-grammar"

    | file :: tail when not (file.StartsWith "--") ->
        match parsed.file with
        | None -> parseArgs tail { parsed with file = Some file }
        | Some _ -> Error "Only one input file is allowed"

    | [] -> Ok parsed

    | arg :: _ -> Error $"Unknown argument: {arg}"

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
    | p when p.file.IsSome -> Program.Start(args, p.file.Value)
    | p when p.installGrammar.IsSome ->
        printfn "unhandled"
        0
    | _ -> Program.Start(args, null)
