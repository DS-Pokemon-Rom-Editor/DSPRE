using System;
using AvaloniaEdit.Highlighting;

namespace DSPRE.Avalonia
{
    /// <summary>Script tab highlighting: hg-engine armips files and DSPRE's command lines.</summary>
    public static class AnimScriptSyntax
    {
        private const string ArmipsXshd = @"<?xml version='1.0'?>
<SyntaxDefinition name='ArmipsAnimation' xmlns='http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008'>
  <Color name='Comment'   foreground='#6A9955'/>
  <Color name='String'    foreground='#CE9178'/>
  <Color name='Directive' foreground='#C586C0'/>
  <Color name='Label'     foreground='#4EC9B0' fontWeight='bold'/>
  <Color name='Command'   foreground='#DCDCAA'/>
  <Color name='Number'    foreground='#B5CEA8'/>
  <Color name='Constant'  foreground='#4FC1FF'/>

  <RuleSet name='Values'>
    <Span color='Comment' begin='//'/>
    <Span color='Comment' begin=';'/>
    <Span color='Comment' multiline='true' begin='/\*' end='\*/'/>
    <Span color='String'>
      <Begin>&quot;</Begin>
      <End>&quot;</End>
    </Span>
    <Rule color='Number'>(?&lt;![\w])-?(0[xX][0-9A-Fa-f]+|\d+)\b</Rule>
    <Rule color='Constant'>\b[A-Z][A-Z0-9]*_[A-Z0-9_]*\b</Rule>
  </RuleSet>

  <!-- AvaloniaEdit matches ^ again after each match, so the rest of the line is a span. -->
  <RuleSet ignoreCase='true'>
    <Rule color='Label'>^\s*[A-Za-z_]\w*:</Rule>
    <Import ruleSet='Values'/>
    <Span ruleSet='Values'>
      <Begin color='Directive'>^\s*\.[A-Za-z]\w*</Begin>
      <End>$</End>
    </Span>
    <Span ruleSet='Values'>
      <Begin color='Command'>^\s*[A-Za-z_]\w*\b(?!\s*:)</Begin>
      <End>$</End>
    </Span>
  </RuleSet>
</SyntaxDefinition>";

        private const string CommandsXshd = @"<?xml version='1.0'?>
<SyntaxDefinition name='BattleScriptCommands' xmlns='http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008'>
  <Color name='Comment' foreground='#6A9955'/>
  <Color name='Command' foreground='#DCDCAA'/>
  <Color name='Field'   foreground='#9CDCFE'/>
  <Color name='Number'  foreground='#B5CEA8'/>
  <Color name='Value'   foreground='#4FC1FF'/>

  <RuleSet name='Values'>
    <Span color='Comment' begin='//'/>
    <Rule color='Field'>\b[A-Za-z_]\w*(?==)</Rule>
    <Rule color='Number'>(?&lt;![\w])-?(0[xX][0-9A-Fa-f]+|\d+)\b</Rule>
    <Rule color='Value'>(?&lt;==)[A-Za-z_]\w*</Rule>
  </RuleSet>

  <RuleSet>
    <Span color='Comment' begin='//'/>
    <Span color='Comment' begin='^\s*\#'/>
    <Span ruleSet='Values'>
      <Begin color='Command'>^\s*[A-Za-z_]\w*</Begin>
      <End>$</End>
    </Span>
  </RuleSet>
</SyntaxDefinition>";

        private static readonly Lazy<IHighlightingDefinition> ArmipsDefinition = new(() => Views.Controls.SyntaxColors.Load(ArmipsXshd, "AnimScriptSyntax.Armips"));
        private static readonly Lazy<IHighlightingDefinition> CommandsDefinition = new(() => Views.Controls.SyntaxColors.Load(CommandsXshd, "AnimScriptSyntax.Commands"));

        public static IHighlightingDefinition Armips => ArmipsDefinition.Value;
        public static IHighlightingDefinition Commands => CommandsDefinition.Value;
    }
}
