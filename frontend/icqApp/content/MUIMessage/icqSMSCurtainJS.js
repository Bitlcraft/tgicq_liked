function component(CurtainSMS)
{
	this.mCurtain;//object for the data 
	this.mCurrentStateData;//object for status cases 
	this.mElements;//object for the text 
}

function SMSCurtain(htmlElement,resourcePath)
{
	this.htmlElement = htmlElement;//DOM where DIV should be created
	this.mImgResPath = resourcePath;// folder where images will be stored
}


component.prototype.Init = function(htmlElement,resourcePath)
{
	this.mCurtain = new SMSCurtain(htmlElement,resourcePath);//object for the data 
	/*****************************  The Curtian div ****/	
	var html_str  = '<table cellpadding="0" cellspacing="0" style="width:100%;background-color:#CCEEF2;" dir="ltr">';
	html_str  += '<tr>';
	html_str  += '<td style="height:7px;width:5px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-top-left.gif\');background-repeat: no-repeat;background-position: 0px 0px"></td>';
	html_str  += '<td style="height:7px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-top-middle.gif\');background-repeat: repeat-x;background-position: 0px"></td>';
	html_str  += '<td style="height:7px;width:5px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-top-right.gif\');background-repeat: no-repeat;background-position: 0px 0px"></td>';
	html_str  += '</tr>';
	html_str  += '<tr>';
	html_str  += '<td style="width:5px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-left.gif\');background-position: 0px 0px;background-repeat: repeat-y;"></td>';
	html_str  += '<td dir="'+htmlElement.currentStyle.direction+'">';
	/*******************************************************************************/
	html_str  +='<div class="D-Cur-2-X">';
	html_str  +='<a href="http://actionCloseCurtain"><img src="'+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/x-close.gif" border=0></a>';
	html_str  +='</div>';
	html_str  += '<table cellpadding="0" cellspacing="0" id="Error-Notic">';
	html_str  += '<tr>';
	html_str  += '<td class="D-Cur-2-1-1" id="D-Cur-IMG-2" rowspan="2"></td>';
	html_str  += '<td class="D-Cur-2-1-2" id="D-Cur-2-1-2-1"></td>';
	html_str  += '</tr>';
	html_str  += '<tr>';
	html_str  += '<td id="D-Cur-2-1-2-2" class="D-Cur-2-1-2-2"></td>';
	html_str  += '</tr>';
	html_str  += '</table>';
	html_str  +='<div id="Balance-Notic">';
		html_str  +='<div class="D-Cur-2-1-1" id="D-Cur-IMG-1"></div>'; //icon div
		html_str  +='<div class="D-Cur-2-1-2">';
			html_str  +='<div>';
				html_str  +='<div class="D-Cur-2-1-2-1">';
					html_str  +='<div class="S-2-1-1-1"  id="S-2-1-1-1"></div>'; // you have.... div
					html_str  +='<div class="S-2-1-1-4" id="progressImg"></div>'; //bar div
				html_str  +='</div>';
				html_str  +='<div class="S-2-1-1-5" id="S-2-1-1-5"></div>'; //more info div
			html_str  +='</div>';
		html_str  +='</div>';
	html_str  +='</div>';
	/*******************************************************************************/
	html_str  += '</td>';
	html_str  += '<td style="width:5px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-right.gif\');background-position: 0px 0px;background-repeat: repeat-y;"></td>';
	html_str  += '</tr>';
	html_str  += '<tr>';
	html_str  += '<td style="height:5px;width:5px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-corner-left.gif\');background-repeat: no-repeat;background-position: 0px 0px"></td>';
	html_str  += '<td style="background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-bottom-middle.gif\');background-repeat: repeat-x;background-position: 0px 0px"></td>';
	html_str  += '<td style="height:5px;width:5px;background-image: url(\''+resourcePath+'/IMAGES/Common/IcqDhtmlObjects/SMS/blip-corner-right.gif\');background-repeat: no-repeat;background-position: 0px 0px"></td>';
	html_str  += '</tr>';
	html_str  += '</table>';
	/**END - The Curtian div ****************************************/

	htmlElement.innerHTML = html_str;
	var htmlDoc = htmlElement.document;

	this.mElements = new Object();
	/* General Content *********************/
	this.mElements['D-Cur'] 		= htmlDoc.getElementById(htmlElement.id);
	this.mElements['Balance-Notic'] = htmlDoc.getElementById('Balance-Notic');
	this.mElements['Error-Notic'] 	= htmlDoc.getElementById('Error-Notic');
	this.mElements['progressImg'] 	= htmlDoc.getElementById('progressImg');
	/* Balance Content ********************/
	this.mElements['S-2-1-1-1'] 	= htmlDoc.getElementById('S-2-1-1-1');
	this.mElements['S-2-1-1-5'] 	= htmlDoc.getElementById('S-2-1-1-5');
	this.mElements['D-Cur-IMG-1'] 	= htmlDoc.getElementById('D-Cur-IMG-1');
	this.mElements['D-Cur-IMG-2'] 	= htmlDoc.getElementById('D-Cur-IMG-2');
	/* Error Content *********************/
	this.mElements['D-Cur-2-1-2-1'] = htmlDoc.getElementById('D-Cur-2-1-2-1');
	this.mElements['D-Cur-2-1-2-2'] = htmlDoc.getElementById('D-Cur-2-1-2-2');	
}

component.prototype.SetState = function(stateName,stateData)
{
	this.mCurrentStateData = stateData;	
	
	switch(stateName)
	{
			case 'Hidden': 
				this.mElements['D-Cur'].style.display='none';
				break;
			
			case 'NonSms':
				this.mElements['D-Cur'].style.display='block';
				this.mElements['Error-Notic'].style.display='block';
				this.mElements['Balance-Notic'].style.display='none';
				this.mElements['D-Cur-IMG-2'].innerHTML='<img src="'+this.mCurtain.mImgResPath+'/IMAGES/Common/IcqDhtmlObjects/SMS/info_alert_small.gif" border=0>';
				this.mElements['D-Cur-IMG-1'].innerHTML='';
				this.mElements['progressImg'].innerHTML='';
				this.mElements['D-Cur-2-1-2-1'].innerHTML=stateData.text;
				this.mElements['D-Cur-2-1-2-2'].innerHTML='<a class="LNK" href="'+stateData.URL+'">'+stateData.URLText+'</a>';
				this.mElements['S-2-1-1-5'].innerHTML='';
				break;

			case 'Balance':
				var ImgSize = GetBalanceProgressImage(stateData.balance);
				
				this.mElements['D-Cur'].style.display='block';
				this.mElements['Error-Notic'].style.display='none';
				this.mElements['Balance-Notic'].style.display='block';
				this.mElements['D-Cur-IMG-1'].innerHTML='<img src="'+this.mCurtain.mImgResPath+'/IMAGES/Common/IcqDhtmlObjects/SMS/warning_alert_small.gif" border=0>';
				this.mElements['D-Cur-IMG-2'].innerHTML='';
				this.mElements['progressImg'].innerHTML='<img src="'+this.mCurtain.mImgResPath+'/IMAGES/Common/IcqDhtmlObjects/SMS/sms-progress-bar-'+ImgSize+'.png" border="0" />';
				this.mElements['S-2-1-1-1'].innerHTML=stateData.text;
				this.mElements['S-2-1-1-5'].innerHTML='<a class="LNK" href="'+stateData.URL+'">'+stateData.URLText+'</a>';
				break;
			
			case 'Error':
				this.mElements['D-Cur'].style.display='block';
				this.mElements['Error-Notic'].style.display='block';
				this.mElements['Balance-Notic'].style.display='none';
				this.mElements['D-Cur-IMG-2'].innerHTML='<img src="'+this.mCurtain.mImgResPath+'/IMAGES/Common/IcqDhtmlObjects/SMS/stop_alert_small.gif" border=0>';
				this.mElements['D-Cur-IMG-1'].innerHTML='';
				this.mElements['progressImg'].innerHTML='';
				this.mElements['D-Cur-2-1-2-1'].innerHTML=stateData.text;
				this.mElements['D-Cur-2-1-2-2'].innerHTML='<a class="LNK" href="'+stateData.URL+'">'+stateData.URLText+'</a>';
				this.mElements['S-2-1-1-5'].innerHTML='';
				break;
	}
}

function GetBalanceProgressImage(Balance){
	if(Balance>=50){
		var ImgSize = '10';
	} else {
		var ImgSize = Math.round(Balance*0.2);
	}
	return ImgSize;
}
