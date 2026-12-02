namespace AquaDeck.Core.Drawing;

/// <summary>
/// Символи рибки в пікселях. У прошивці це шрифт Helvetica 8pt,
/// тут — спрощена сітка 5x7, щоб демо в застосунку було схоже на плату.
/// </summary>
public static class Glyphs
{
    public static readonly string[] Less =
    {
        "...#.",
        "..#..",
        ".#...",
        "#....",
        ".#...",
        "..#..",
        "...#.",
    };

    public static readonly string[] Greater =
    {
        ".#...",
        "..#..",
        "...#.",
        "....#",
        "...#.",
        "..#..",
        ".#...",
    };

    public static readonly string[] Open =
    {
        "...#.",
        "..#..",
        ".#...",
        ".#...",
        ".#...",
        "..#..",
        "...#.",
    };

    public static readonly string[] Close =
    {
        ".#...",
        "..#..",
        "...#.",
        "...#.",
        "...#.",
        "..#..",
        ".#...",
    };

    public static readonly string[] Eye =
    {
        ".....",
        ".....",
        ".##..",
        "#..#.",
        "#..#.",
        ".##..",
        ".....",
    };

    public static IReadOnlyList<string> For(char c) => c switch
    {
        '<' => Less,
        '>' => Greater,
        '(' => Open,
        ')' => Close,
        'o' or 'O' => Eye,
        _ => Less,
    };
}
