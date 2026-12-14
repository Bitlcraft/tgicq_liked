/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/dialog/dialog.js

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

 File Name:   dialog.js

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

var m_oResults;
var m_sDialogType;
var m_oCenterParent = null;
var k_dialogTypeOK = "alert";
var k_dialogTypeConfirm = "confirm";
var k_dialogTypePrompt = "prompt";
var k_dialogTypeCheckboxConfirm = "checkboxConfirm";
function onConstructed()
{
    var sTitle, sText, sSubText;
    var sConfirmButton, sCancelButton, sAlternateButton;
    var sAlternateButtonIndex = "2";
    var sChecked, sCheckText;
    var sInputText, sWindowIcon, sMessageIcon, sErrorCode;
    var sSize, sWidth, sHeight, sMessageIconWidth, sMessageIconHeight;
    var params = scene.paramsDictionary;
    if(params)
    {
        var keys = params.allKeys();
        for(var i=0;i<keys.count;i++)
        {
            var key = keys.getValue(i);
            switch(key)
            {
                case "titleText":
                    sTitle = params.valueForKey(key);
                    break;
                case "bodyText":
                    sText = params.valueForKey(key);
                    break;
                case "subText":
                    sSubText = params.valueForKey(key);
                    break;
                case "dialogType":
                    m_sDialogType = params.valueForKey(key);
                    break;
                case "confirmButton":
                    sConfirmButton = params.valueForKey(key);
                    break;
                case "cancelButton":
                    sCancelButton = params.valueForKey(key);
                    break;
                case "alternateButton":
                    sAlternateButton = params.valueForKey(key);
                    break;
                case "alternateButtonIndex":
                    sAlternateButtonIndex = params.valueForKey(key);
                    break;
                case "results":
                    m_oResults = params.valueForKey(key);
                    break;
                case "checked":
                    sChecked = params.valueForKey(key);
                    break;
                case "checkText":
                    sCheckText = params.valueForKey(key);
                    break;
                case "inputText":
                    sInputText = params.valueForKey(key);
                    break;
                case "windowIcon":
                    sWindowIcon = params.valueForKey(key);
                    break;
                case "messageIcon":
                    sMessageIcon = params.valueForKey(key);
                    break;
                case "errorCode":
                    sErrorCode = params.valueForKey(key);
                    break;
                case "size":
                    sSize = params.valueForKey(key);
                    break;
                case "width":
                    sWidth = params.valueForKey(key);
                    break;
                case "height":
                    sHeight = params.valueForKey(key);
                    break;
                case "centerOverBox":
                    m_oCenterParent = params.valueForKey(key);
                    break;
                case "messageIconWidth":
                    sMessageIconWidth = params.valueForKey(key);
                    break;
                case "messageIconHeight":
                    sMessageIconHeight = params.valueForKey(key);
                    break;
            }
        }
        params = null;
    }
    var accDescription = "";
    if(!m_sDialogType) m_sDialogType = k_dialogTypeOK;
    if(m_oResults) m_oResults.results = false;
    if(sTitle)
        scene.rootBox.setAttribute("title", sTitle);
    if(sText)
    {
        accDescription += sText;
        scene.getBoxById("textArea").value = sText;
    }
    if(sSubText)
    {
        accDescription += ", " + sSubText;
        scene.getBoxById("subTextArea").collapsed = false;
        scene.getBoxById("subTextArea").value = sSubText;
    }
    scene.rootBox.setAttribute("accDescription", sText);
    if(sConfirmButton)
        scene.getBoxById("btnYes").setAttribute("label", sConfirmButton);
    if(sCancelButton)
        scene.getBoxById("btnNo").setAttribute("label", sCancelButton);
    if(sAlternateButton)
        scene.getBoxById("btnAlt").setAttribute("label", sAlternateButton);
    if(sAlternateButtonIndex != "2")
        scene.getBoxById("buttonGroup").insertChildAt(scene.getBoxById("btnAlt"),sAlternateButtonIndex);
    if(sWindowIcon)
        scene.rootBox.setAttribute("icon", sWindowIcon);
    if(sMessageIcon)
    {
        var oIconBox = scene.getBoxById("messageIcon");
        oIconBox.src = sMessageIcon;
        oIconBox.collapsed = false;
        if (sMessageIconWidth)
            oIconBox.width = sMessageIconWidth;
        if (sMessageIconHeight)
            oIconBox.height = sMessageIconHeight;
        if(!sText)
        {
            oIconBox.setStyle("margin", "0");
            oIconBox.parent.setStyle("hAlign", "center");
            scene.getBoxById("textArea").collapsed = true;
        }
        oIconBox = null;
    }
    if(sErrorCode)
    {
        scene.getBoxById("errorCode").value = sErrorCode;
        scene.getBoxById("errorContainer").collapsed = false;
    }
    var bAutoSize = true;
    if(sSize)
    {
        bAutoSize = false;
        if(sSize == "small")
        {
            scene.rootBox.styleId = "aolSmallDialog";
        }
        else if(sSize == "medium")
        {
            scene.rootBox.styleId = "aolMediumDialog";
        }
        else if(sSize == "large")
        {
            scene.rootBox.styleId = "aolLargeDialog";
        }
        else if(sSize == "custom" && sWidth && sHeight)
        {
            scene.rootBox.setStyle("width", sWidth);
            scene.rootBox.setStyle("height", sHeight);
        }
        else
            bAutoSize = true;
    }
    if(bAutoSize)
    {
        scene.rootBox.setStyle("width", "300");
        scene.rootBox.setStyle("height", "auto");
    }
    if(m_sDialogType == k_dialogTypeOK)
    {
        scene.getBoxById("btnNo").collapsed = true;
    }
    else if(m_sDialogType == k_dialogTypePrompt)
    {
        if(!sInputText)
            sInputText = '';
        scene.getBoxById("promptInput").value = sInputText;
        scene.getBoxById("promptInput").collapsed = false;
    }
    else if(m_sDialogType == k_dialogTypeCheckboxConfirm)
    {
        scene.getBoxById("dialogBody").setStyle("minHeight", "40");
        scene.getBoxById("checkboxContainer").collapsed = false;
        if(sChecked && sChecked == "true")
            scene.getBoxById("checkBox").setAttribute("toggled", "true");
        if(sCheckText)
            scene.getBoxById("checkBox").setAttribute("label", sCheckText);
    }
}
function onInitialized()
{
    if (m_oCenterParent)
    {
        var x = (m_oCenterParent.screenX + (m_oCenterParent.boxWidth/2)) - (scene.rootBox.boxWidth/2);
        var y = (m_oCenterParent.screenY + (m_oCenterParent.boxHeight/2)) - (scene.rootBox.boxHeight/2);
        scene.rootBox.setStyle("left", x);
        scene.rootBox.setStyle("top", y);
    }
}
function onPresented()
{
    if(m_sDialogType == k_dialogTypePrompt)
        scene.getBoxById("promptInput").focus();
    else
        scene.getBoxById("btnYes").focus();
}
function onYes()
{
    if(m_oResults)
    {
        m_oResults.results = true;
        m_oResults.buttonLabel = scene.getBoxById("btnYes").label;
    }
    scene.close();
}
function onNo()
{
    if(m_oResults)
    {
        m_oResults.results = false;
        m_oResults.buttonLabel = scene.getBoxById("btnNo").label;
    }
    scene.close();
}
function onAlternative()
{
    if(m_oResults)
    {
        m_oResults.results = false;
        m_oResults.buttonLabel = scene.getBoxById("btnAlt").label;
    }
    scene.close();
}
function onClose()
{
    if(m_oResults)
    {
        if(scene.getBoxById("checkBox").getAttribute("toggled") == "true")
            m_oResults.checked = true;
        else
            m_oResults.checked = false;
        m_oResults.inputText = scene.getBoxById("promptInput").value;
    }
}
