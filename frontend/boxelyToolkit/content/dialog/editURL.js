/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/dialog/editURL.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/
/***************************************************************************

 File Name:   editURL.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/

function onInitialized()
{
   var windowIcon = null;
   var isSheet = false;
   var dict = scene.paramsDictionary;
   if (dict)
   {
        var dialogType = getDictionaryValue(dict, "dialogType");
        isSheet = (dialogType != null);
        windowIcon = getDictionaryValue(dict, "windowIcon");
   }
    if(windowIcon)
        scene.rootBox.setAttribute("icon", windowIcon);
   if (!isSheet)
   {
        scene.layout();
   }
   else
   {
        if (dict)
        {
            var titleText = getDictionaryValue(dict, "titleText");
            if (titleText == null)
            {
                var title = appUtils.getString("ee://aol/boxelyToolkit", "editURL.dialog.title");
                setDictionaryValue(dict, "titleText", title);
            }
        }
        initSheetDialog();
   }
}
function onPresented()
{
    try
    {
        var dict = scene.paramsDictionary;
        if (dict)
        {
            var linkText = getDictionaryValue(dict, "href");
            var uri = scene.getBoxById("uri");
            if (uri && linkText)
            {
                uri.value = linkText;
            }
            var descText = getDictionaryValue(dict, "description");
            var description = scene.getBoxById("description");
            if (description && descText)
            {
                descText = descText.replace( /<BR\/?>/ig, "\r" );
                description.value = descText.replace( /<[^>]*>/ig, "" );
            }
        }
    }
    catch (e)
    {
    }
}
function entitize(inString)
{
    var outString = "";
    var index = 0;
    for (var index = 0; index<inString.length; index++)
    {
        var escapedChar = inString.charAt(index);
        switch (escapedChar)
        {
            case "<":
                outString += "&lt;";
                break;
            case ">":
                outString += "&gt;";
                break;
            case " ":
                outString += "&nbsp;";
                break;
            default:
                outString += escapedChar;
                break;
        }
    }
    return outString;
}
var g_lastEscaped = "";
function onURLModified()
{
    var uri = scene.getBoxById("uri");
    var encoded = encodeURI(uri.value);
    var hideWarning = (uri.value == encoded);
    var warning = scene.getBoxById("encodeWarning");
    if (warning)
    {
        warning.hidden = hideWarning;
    }
}
function onOk()
{
    try
    {
        var dict = scene.paramsDictionary;
        if (dict)
        {
            var urlString = null;
            var uri = scene.getBoxById("uri");
            var descBox = scene.getBoxById("description");
            var description = descBox.value;
            description = description.replace( /</ig, "&lt;" );
            description = description.replace( />/ig, "&gt;" );
            if (uri && uri.value)
            {
                urlString = uri.value;
                if (!description || (""==description))
                    description = urlString;
                var pos = urlString.search(/\W/g);
                if ( 0 <= pos )
                {
                    if ( ':' != urlString.charAt(pos) )
                    {
                        urlString = "http://" + uri.value;
                    }
                }
                else
                {
                    urlString = "http://" + uri.value;
                }
            }
            if (description && urlString)
            {
                urlString = encodeURI( urlString );
                var anchorTag = "<A href=\"" + urlString + "\">" + description + "</A>";
                dict.setValueForKey(anchorTag, "link");
                dict.setValueForKey(urlString, "href");
                dict.setValueForKey(description, "description");
                urlString = null;
            }
        }
    }
    catch(err)
    {
    }
    scene.close();
}
function onCancel()
{
    try
    {
        var dict = scene.paramsDictionary;
        if (dict)
        {
            dict.setValueForKey("", "link");
        }
    }
    catch(err)
    {
    }
    scene.close();
}
function urlChanged()
{
    var urlInput = shell.currentEventTargetBox;
    if (urlInput)
    {
        var  button = scene.getBoxById("btnYes");
        if ( button )
        {
            if ("" != urlInput.value.replace(/\s/g, ""))
            {
                button.disabled = false;
            }
            else
            {
                button.disabled = true;
            }
        }
    }
}
function getDictionaryValue(dictionary, key)
{
    if (dictionary)
    {
        try
        {
            return dictionary.valueForKey(key);
        }
        catch (e)
        {
            return null;
        }
    }
    else
    {
        return null;
    }
}
function setDictionaryValue(dictionary, key, value)
{
    if (dictionary)
    {
        try
        {
            dictionary.setValueForKey(value, key);
        }
        catch (e)
        {
        }
    }
}