(function(){
  var outline=document.querySelector('.outline');
  var fadeTop=document.querySelector('.sb-fade-top');
  var fadeBottom=document.querySelector('.sb-fade-bottom');
  if(!outline) return;
  function updateFade(){
    var scrolledDown=outline.scrollTop>2;
    var more=outline.scrollHeight-outline.clientHeight-outline.scrollTop>2;
    if(fadeTop) fadeTop.classList.toggle('on', scrolledDown);
    if(fadeBottom) fadeBottom.classList.toggle('on', more);
  }
  outline.addEventListener('scroll',updateFade,{passive:true});
  window.addEventListener('resize',updateFade);
  updateFade();
})();
